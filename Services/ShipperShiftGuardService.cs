// ============================================================================
// ShipperShiftGuardService.cs — Trợ lý cảnh báo ca làm việc, ước lượng tiến độ giao & kiểm soát COD (chỉ đọc).
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

// Strictly read-only Shift & COD Guard scoped to a single Shipper (MaNhanVien).
public sealed class ShipperShiftGuardService(ApplicationDbContext db, TimeProvider clock)
{
    private const decimal DefaultMinutesPerDelivery = 20m;

    public async Task<ShipperShiftGuardDto> EvaluateAsync(
        string shipperId,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetLocalNow().DateTime;
        var from30 = now.Date.AddDays(-29);

        var openShifts = await db.PhanCongCas.AsNoTracking()
            .Include(p => p.CaLamViec)
            .Where(p => p.MaNhanVien == shipperId
                && p.ThoiGianChot == null
                && p.TrangThai != "Đã hủy"
                && p.NgayLam >= now.Date.AddDays(-1)
                && p.NgayLam <= now.Date.AddDays(1))
            .OrderBy(p => p.NgayLam)
            .ToListAsync(cancellationToken);

        PhanCongCa? currentShift = null;
        DateTime? shiftStart = null;
        DateTime? shiftEnd = null;

        foreach (var s in openShifts)
        {
            if (s.CaLamViec == null) continue;
            var (start, end) = DeliveryShiftService.GetWindow(s.CaLamViec, s.NgayLam);
            var effectiveEnd = s.ChoPhepNhanDen.HasValue && s.ChoPhepNhanDen.Value > end
                ? s.ChoPhepNhanDen.Value
                : end;

            if (now >= start && now <= effectiveEnd)
            {
                currentShift = s;
                shiftStart = start;
                shiftEnd = effectiveEnd;
                break;
            }
        }

        // If no shift covers right now, pick the earliest open shift of today (or overdue unclosed shift)
        if (currentShift == null)
        {
            var candidate = openShifts.FirstOrDefault(s => s.CaLamViec != null && s.NgayLam.Date == now.Date)
                ?? openShifts.FirstOrDefault(s => s.CaLamViec != null);
            if (candidate != null)
            {
                var (start, end) = DeliveryShiftService.GetWindow(candidate.CaLamViec!, candidate.NgayLam);
                currentShift = candidate;
                shiftStart = start;
                shiftEnd = candidate.ChoPhepNhanDen.HasValue && candidate.ChoPhepNhanDen.Value > end
                    ? candidate.ChoPhepNhanDen.Value
                    : end;
            }
        }

        var activeJourneys = await db.HanhTrinhDonHangs.AsNoTracking()
            .Include(h => h.DonHang)
            .Where(h => h.MaNhanVien == shipperId && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai))
            .ToListAsync(cancellationToken);

        var activeCount = activeJourneys.Count;
        var currentWeight = activeJourneys.Sum(h => h.DonHang?.KhoiLuongThucTe ?? h.DonHang?.TongKhoiLuong ?? 0m);

        var unreturnedFailed = await db.HanhTrinhDonHangs.AsNoTracking()
            .CountAsync(h => h.MaNhanVien == shipperId
                && (h.TrangThai == DeliveryJourneyState.Failed || h.TrangThai == DeliveryTaskKind.ReturnFailed)
                && h.TrangThaiXuLyThatBai != FailedDeliveryResolutionState.Returned, cancellationToken);

        var histDurations = await db.HanhTrinhDonHangs.AsNoTracking()
            .Where(h => h.MaNhanVien == shipperId
                && h.TrangThai == DeliveryJourneyState.Succeeded
                && h.ThoiGianHoanThanh != null
                && h.ThoiGianHoanThanh >= from30)
            .Select(h => new { h.ThoiGianTiepNhan, Completed = h.ThoiGianHoanThanh!.Value })
            .ToListAsync(cancellationToken);

        var validMinutes = histDurations
            .Where(x => x.Completed >= x.ThoiGianTiepNhan)
            .Select(x => Math.Clamp((decimal)(x.Completed - x.ThoiGianTiepNhan).TotalMinutes, 5m, 120m))
            .ToList();

        decimal avgMinutes;
        string paceBasis;
        if (validMinutes.Count >= 3)
        {
            avgMinutes = Math.Round(validMinutes.Average(), 1);
            paceBasis = $"Theo tốc độ thực tế 30 ngày ({avgMinutes:N1} phút/đơn từ {validMinutes.Count} đơn)";
        }
        else
        {
            avgMinutes = DefaultMinutesPerDelivery;
            paceBasis = $"Ước tính mặc định ({DefaultMinutesPerDelivery:N0} phút/đơn — chưa đủ 3 đơn lịch sử)";
        }

        var codHeld = await new CodLedgerService(db).HeldAsync(shipperId);

        return EvaluateCore(
            currentShift,
            shiftStart,
            shiftEnd,
            activeCount,
            unreturnedFailed,
            currentWeight,
            avgMinutes,
            paceBasis,
            codHeld,
            now);
    }

    internal static ShipperShiftGuardDto EvaluateCore(
        PhanCongCa? shift,
        DateTime? shiftStart,
        DateTime? shiftEnd,
        int activeDeliveriesCount,
        int unreturnedFailedCount,
        decimal currentBatchWeightKg,
        decimal avgMinutesPerDelivery,
        string paceBasis,
        decimal codHeldAmount,
        DateTime now)
    {
        int? minutesRemaining = shiftEnd.HasValue
            ? (int)Math.Floor((shiftEnd.Value - now).TotalMinutes)
            : null;

        var estimatedMinutesNeeded = activeDeliveriesCount > 0
            ? (int)Math.Ceiling(activeDeliveriesCount * avgMinutesPerDelivery)
            : 0;

        var isLikelyOverrun = minutesRemaining.HasValue
            && activeDeliveriesCount > 0
            && estimatedMinutesNeeded > Math.Max(0, minutesRemaining.Value);

        var hasCheckedIn = shift?.GioVaoThucTe != null;
        var weightLimit = shift?.GioiHanKhoiLuong;
        decimal? weightPct = weightLimit.HasValue && weightLimit.Value > 0
            ? Math.Round(currentBatchWeightKg * 100m / weightLimit.Value, 1)
            : null;

        var alerts = new List<string>();
        var checklist = new List<string>();

        if (shift != null && shiftStart.HasValue && now >= shiftStart.Value && !hasCheckedIn)
        {
            alerts.Add($"Ca {shift.CaLamViec?.TenCa ?? shift.MaCa} đã bắt đầu nhưng bạn chưa điểm danh Check-in.");
        }

        if (minutesRemaining.HasValue && minutesRemaining.Value <= 0 && activeDeliveriesCount > 0)
        {
            alerts.Add($"Ca làm việc đã quá giờ kết thúc ({shiftEnd:HH:mm}), nhưng còn {activeDeliveriesCount} đơn đang hoạt động. Cần liên hệ Admin gia hạn ca hoặc bàn giao lại kho.");
        }
        else if (isLikelyOverrun && minutesRemaining.HasValue)
        {
            alerts.Add($"Ước tính cần khoảng {estimatedMinutesNeeded} phút cho {activeDeliveriesCount} đơn còn lại, vượt quá thời gian còn lại của ca ({minutesRemaining.Value} phút, kết thúc lúc {shiftEnd:HH:mm}). Nên ưu tiên đơn gấp/rủi ro cao hoặc báo Admin hỗ trợ bàn giao.");
        }

        if (codHeldAmount > 0)
        {
            alerts.Add($"Đang giữ {codHeldAmount:N0} đ tiền COD chưa bàn giao. Cần nộp COD tại kho trước khi chốt ca.");
        }

        if (unreturnedFailedCount > 0)
        {
            alerts.Add($"Còn {unreturnedFailedCount} đơn giao thất bại chưa bàn giao hoàn nhập về kho.");
        }

        if (weightPct.HasValue && weightPct.Value >= 85m)
        {
            alerts.Add($"Khối lượng hàng đang giữ ({currentBatchWeightKg:N1} kg) đạt {weightPct.Value:N1}% giới hạn ca ({weightLimit:N1} kg).");
        }

        var canCleanlyClose = activeDeliveriesCount == 0 && unreturnedFailedCount == 0 && codHeldAmount == 0m;

        checklist.Add(activeDeliveriesCount == 0
            ? "Đơn đang giao: 0 đơn (đạt điều kiện chốt ca)."
            : $"Đơn đang giao: còn {activeDeliveriesCount} đơn cần hoàn tất hoặc bàn giao.");
        checklist.Add(unreturnedFailedCount == 0
            ? "Hàng giao thất bại chưa hoàn kho: 0 đơn (đạt)."
            : $"Hàng giao thất bại chưa hoàn kho: còn {unreturnedFailedCount} đơn cần bàn giao kho.");
        checklist.Add(codHeldAmount == 0m
            ? "Tiền COD đang giữ: 0 đ (đạt điều kiện chốt ca)."
            : $"Tiền COD đang giữ: {codHeldAmount:N0} đ cần bàn giao và đối soát.");

        var riskLevel = "An toàn";
        if ((minutesRemaining.HasValue && minutesRemaining.Value <= 0 && activeDeliveriesCount > 0)
            || isLikelyOverrun
            || (minutesRemaining.HasValue && minutesRemaining.Value <= 60 && (codHeldAmount > 0 || unreturnedFailedCount > 0)))
        {
            riskLevel = "Cao";
        }
        else if (alerts.Count > 0)
        {
            riskLevel = "Cảnh báo";
        }

        return new ShipperShiftGuardDto(
            riskLevel,
            shift?.MaPhanCongCa,
            shift?.CaLamViec?.TenCa ?? shift?.MaCa,
            shiftEnd,
            minutesRemaining,
            hasCheckedIn,
            activeDeliveriesCount,
            unreturnedFailedCount,
            avgMinutesPerDelivery,
            paceBasis,
            estimatedMinutesNeeded,
            isLikelyOverrun,
            codHeldAmount,
            Math.Round(currentBatchWeightKg, 2),
            weightLimit,
            weightPct,
            canCleanlyClose,
            alerts,
            checklist,
            now);
    }
}
