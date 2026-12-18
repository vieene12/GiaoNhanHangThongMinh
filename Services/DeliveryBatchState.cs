// ============================================================================
// DeliveryBatchState.cs — Hằng số trạng thái và quy tắc nghiệp vụ của Đợt giao hàng (tối đa 20 đơn/đợt).
// ============================================================================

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
        && batch.HanhTrinhDonHangs.Any(h => h.TrangThai == DeliveryJourneyState.Received)
        && batch.HanhTrinhDonHangs.All(h => h.TrangThai == DeliveryJourneyState.Withdrawn
            || (h.TrangThai == DeliveryJourneyState.Received
                && h.DonHang?.TrangThaiDonHang == DeliveryTaskKind.Ready(h)));

    public static bool IsJourneyReadyToClose(HanhTrinhDonHang journey) =>
        journey.TrangThai == DeliveryJourneyState.Withdrawn
        || (journey.DonHang != null
        && ((journey.TrangThai == DeliveryJourneyState.Succeeded
                && journey.DonHang.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong
                && !journey.DonHang.TonKhos.Any(t => t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock))
            || ((journey.TrangThai == DeliveryJourneyState.Failed || journey.TrangThai == DeliveryTaskKind.ReturnFailed
                    || journey.TrangThai == DeliveryJourneyState.ReturnedToWarehouse)
                && journey.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.Returned
                && (journey.DonHang.TrangThaiDonHang == OrderStateMachine.DaNhapKho
                    || journey.DonHang.TrangThaiDonHang == DeliveryTaskKind.AwaitingSenderReturn
                    || journey.DonHang.TrangThaiDonHang == WarehouseRules.Held)
                && journey.DonHang.TonKhos.Any(t => (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock) && t.MaKhoHang == journey.MaKhoHoan))
            || (journey.TrangThai == DeliveryTaskKind.Returned && journey.DonHang.TrangThaiDonHang == DeliveryTaskKind.Returned
                && !journey.DonHang.TonKhos.Any(t => t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock))));

    public static bool CanWithdrawUnpicked(HanhTrinhDonHang journey, bool hasExport) =>
        !hasExport && (journey.TrangThai == DeliveryJourneyState.WaitingForExport
            || DeliveryJourneyState.IsWaitingForPickup(journey.TrangThai))
        && journey.DonHang?.TrangThaiDonHang == DeliveryTaskKind.Assigned(journey)
        && journey.DonHang.TonKhos.Count(t => t.TrangThai == "Trong kho") == 1;
}

public static class ShiftAssignmentState
{
    public const string Scheduled = "Đã phân công";
    public const string CheckedOut = "Đã check-out";
    public const string Closed = "Đã chốt ca";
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
                && (p.NgayLam.Date == today || p.NgayLam.Date == yesterday || p.ChoPhepNhanDen >= now))
            .ToListAsync();

        return candidates
            .Where(p => CanReceiveNewTask(p, now))
            .OrderByDescending(p => p.NgayLam)
            .FirstOrDefault();
    }

    public async Task<string?> ValidatePickupAsync(HanhTrinhDonHang journey, DateTime now)
    {
        var employeeId = journey.MaNhanVien;
        if (!await _context.NhanViens.AnyAsync(n => n.MaNhanVien == employeeId
            && n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc"))
            return "Shipper được phân công không còn hoạt động hoặc không có vai trò Shipper.";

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
            || !CanReceiveNewTask(batch.PhanCongCa, now))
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
        if (assignment.ChoPhepNhanDen > end && assignment.MaNguoiGiaHan != null && !string.IsNullOrWhiteSpace(assignment.LyDoGiaHan))
            end = assignment.ChoPhepNhanDen.Value;
        return now >= start && now <= end;
    }

    public static bool CanReceiveNewTask(PhanCongCa assignment, DateTime now) =>
        assignment.TrangThai == ShiftAssignmentState.Scheduled && assignment.GioVaoThucTe != null
        && assignment.GioRaThucTe == null && assignment.ThoiGianChot == null && IsActive(assignment, now);

    public static bool HasEnded(PhanCongCa assignment, DateTime now) =>
        assignment.CaLamViec != null && now > GetWindow(assignment.CaLamViec, assignment.NgayLam).End && !IsActive(assignment, now);

    public static bool Overlaps(CaLamViec firstShift, DateTime firstDate, CaLamViec secondShift, DateTime secondDate)
    {
        var first = GetWindow(firstShift, firstDate);
        var second = GetWindow(secondShift, secondDate);
        return first.Start < second.End && second.Start < first.End;
    }

    public static (DateTime Start, DateTime End) GetWindow(CaLamViec shift, DateTime workDate)
    {
        var start = workDate.Date.Add(shift.GioBatDau.TimeOfDay);
        var end = workDate.Date.Add(shift.GioKetThuc.TimeOfDay);
        if (end <= start) end = end.AddDays(1);
        return (start, end);
    }
}
