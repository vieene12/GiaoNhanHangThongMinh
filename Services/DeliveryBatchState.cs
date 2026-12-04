using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public static class DeliveryBatchState
{
    public const int MaximumOrders = 20;
    public const string Open = "Đang nhận đơn";
    public const string Delivering = "Đang giao";
    public const string Completed = "Đã hoàn thành";
    public static readonly string[] ActiveStates = { Open, Delivering };

    public static IQueryable<string> OrdersInUnclosedBatches(IQueryable<HanhTrinhDonHang> journeys) =>
        journeys.Where(h => h.TrangThai != DeliveryJourneyState.Withdrawn
                && h.DotGiaoHang != null && h.DotGiaoHang.TrangThai != Completed)
            .Select(h => h.MaDonHang);

    public static bool CanAcceptOrder(int currentOrderCount, string state = Open) =>
        state == Open && currentOrderCount >= 0 && currentOrderCount < MaximumOrders;

    public static bool CanStart(DotGiaoHang batch) =>
        batch.TrangThai == Open
        && batch.HanhTrinhDonHangs.Count is > 0 and <= MaximumOrders
        && batch.HanhTrinhDonHangs.All(h => h.TrangThai == DeliveryJourneyState.Received
            && h.DonHang?.TrangThaiDonHang == OrderStateMachine.ChoXuatPhat);

    public static bool IsJourneyReadyToClose(HanhTrinhDonHang journey) =>
        journey.TrangThai == DeliveryJourneyState.Withdrawn
        || (journey.DonHang != null
        && ((journey.TrangThai == DeliveryJourneyState.Succeeded
                && journey.DonHang.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong
                && !journey.DonHang.TonKhos.Any(t => t.TrangThai == "Trong kho"))
            || (journey.TrangThai == DeliveryJourneyState.Failed
                && journey.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.Returned
                && journey.DonHang.TrangThaiDonHang == OrderStateMachine.DaNhapKho
                && journey.DonHang.TonKhos.Any(t => t.TrangThai == "Trong kho" && t.MaKhoHang == journey.MaKhoHoan))));

    public static bool CanWithdrawUnpicked(HanhTrinhDonHang journey, bool hasExport) =>
        !hasExport && DeliveryJourneyState.IsWaitingForPickup(journey.TrangThai)
        && journey.DonHang?.TrangThaiDonHang == OrderStateMachine.DaPhanCong
        && journey.DonHang.TonKhos.Count(t => t.TrangThai == "Trong kho") == 1;
}

public static class ShiftAssignmentState
{
    public const string Scheduled = "Đã phân công";
}

public sealed class DeliveryShiftService
{
    private readonly ApplicationDbContext _context;

    public DeliveryShiftService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<PhanCongCa?> FindActiveAssignmentAsync(string employeeId, DateTime now)
    {
        var today = now.Date;
        var yesterday = today.AddDays(-1);
        var candidates = await _context.PhanCongCas
            .Include(p => p.CaLamViec)
            .Where(p => p.MaNhanVien == employeeId
                && p.TrangThai == ShiftAssignmentState.Scheduled
                && (p.NgayLam.Date == today || p.NgayLam.Date == yesterday))
            .ToListAsync();

        return candidates
            .Where(p => IsActive(p, now))
            .OrderByDescending(p => p.NgayLam)
            .FirstOrDefault();
    }

    public async Task<string?> ValidatePickupAsync(HanhTrinhDonHang journey, DateTime now)
    {
        var employeeId = journey.MaNhanVien;
        if (!await _context.NhanViens.AnyAsync(n => n.MaNhanVien == employeeId
            && n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc"))
            return "Shipper được phân công không còn hoạt động hoặc không có vai trò Shipper tại kho.";

        if (string.IsNullOrWhiteSpace(journey.MaTuyen)
            || !await _context.PhanCongTuyens.AnyAsync(p => p.MaNhanVien == employeeId
                && p.MaTuyen == journey.MaTuyen && p.NgayBatDau <= now
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now)))
            return "Hành trình chưa có tuyến hợp lệ hoặc Shipper không được phân công tuyến này.";

        if (string.IsNullOrWhiteSpace(journey.MaDotGiaoHang))
            return "Hành trình chưa thuộc đợt giao hàng hợp lệ.";

        var batch = await _context.DotGiaoHangs
            .Include(d => d.PhanCongCa)
                .ThenInclude(p => p!.CaLamViec)
            .Include(d => d.HanhTrinhDonHangs)
            .FirstOrDefaultAsync(d => d.MaDotGiaoHang == journey.MaDotGiaoHang);
        return ValidatePickupBatch(journey, batch, now);
    }

    public static string? ValidatePickupBatch(HanhTrinhDonHang journey, DotGiaoHang? batch, DateTime now)
    {
        if (batch?.PhanCongCa == null
            || batch.MaDotGiaoHang != journey.MaDotGiaoHang
            || batch.TrangThai != DeliveryBatchState.Open
            || batch.PhanCongCa.MaNhanVien != journey.MaNhanVien
            || batch.PhanCongCa.TrangThai != ShiftAssignmentState.Scheduled
            || !IsActive(batch.PhanCongCa, now))
            return "Chỉ được quét nhận đơn trong đợt đang nhận đơn và ca còn hiệu lực của Shipper được phân công.";

        if (!batch.HanhTrinhDonHangs.Any(h => h.MaHanhTrinh == journey.MaHanhTrinh
            && h.MaDonHang == journey.MaDonHang && h.MaNhanVien == journey.MaNhanVien))
            return "Hành trình không thuộc đợt giao của Shipper được phân công.";

        return batch.HanhTrinhDonHangs.Count <= DeliveryBatchState.MaximumOrders
            ? null
            : $"Đợt giao vượt quá giới hạn {DeliveryBatchState.MaximumOrders} đơn.";
    }

    public static bool IsActive(PhanCongCa assignment, DateTime now)
    {
        if (assignment.CaLamViec == null) return false;
        var (start, end) = GetWindow(assignment.CaLamViec, assignment.NgayLam);
        return now >= start && now <= end;
    }

    public static bool HasEnded(PhanCongCa assignment, DateTime now) =>
        assignment.CaLamViec != null && now > GetWindow(assignment.CaLamViec, assignment.NgayLam).End;

    public static bool Overlaps(CaLamViec firstShift, DateTime firstDate, CaLamViec secondShift, DateTime secondDate)
    {
        var first = GetWindow(firstShift, firstDate);
        var second = GetWindow(secondShift, secondDate);
        return first.Start < second.End && second.Start < first.End;
    }

    private static (DateTime Start, DateTime End) GetWindow(CaLamViec shift, DateTime workDate)
    {
        var start = workDate.Date.Add(shift.GioBatDau.TimeOfDay);
        var end = workDate.Date.Add(shift.GioKetThuc.TimeOfDay);
        if (end <= start) end = end.AddDays(1);
        return (start, end);
    }
}
