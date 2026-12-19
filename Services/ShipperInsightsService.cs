// ============================================================================
// ShipperInsightsService.cs — Tổng hợp thống kê năng suất cá nhân 7/30 ngày cho Shipper (chỉ đọc).
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

// Strictly read-only self-insights scoped to a single Shipper (MaNhanVien).
public sealed class ShipperInsightsService(ApplicationDbContext db, TimeProvider clock)
{
    public async Task<ShipperInsightsDto> GetInsightsAsync(
        string shipperId,
        string shipperName,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetLocalNow().DateTime;
        var from30 = now.Date.AddDays(-29);
        var from7 = now.Date.AddDays(-6);

        var journeys30 = await db.HanhTrinhDonHangs.AsNoTracking()
            .Include(h => h.DonHang)
            .Where(h => h.MaNhanVien == shipperId
                && ((h.ThoiGianHoanThanh ?? h.ThoiGianTiepNhan) >= from30))
            .ToListAsync(cancellationToken);

        var finished30 = journeys30
            .Where(h => h.TrangThai is DeliveryJourneyState.Succeeded or DeliveryJourneyState.Failed)
            .ToList();

        var delivered30 = finished30.Count(h => h.TrangThai == DeliveryJourneyState.Succeeded);
        var failed30 = finished30.Count(h => h.TrangThai == DeliveryJourneyState.Failed);
        var total30 = finished30.Count;
        var rate30 = total30 > 0 ? Math.Round(delivered30 * 100m / total30, 1) : 0m;

        var finished7 = finished30
            .Where(h => (h.ThoiGianHoanThanh ?? h.ThoiGianTiepNhan) >= from7)
            .ToList();
        var delivered7 = finished7.Count(h => h.TrangThai == DeliveryJourneyState.Succeeded);
        var failed7 = finished7.Count(h => h.TrangThai == DeliveryJourneyState.Failed);
        var total7 = finished7.Count;
        var rate7 = total7 > 0 ? Math.Round(delivered7 * 100m / total7, 1) : 0m;

        var redelivery30 = finished30.Count(h => (h.DonHang?.SoLanGiaoKhach ?? 0) >= 2);

        var shifts30 = await db.PhanCongCas.AsNoTracking()
            .CountAsync(p => p.MaNhanVien == shipperId
                && p.NgayLam >= from30
                && p.TrangThai != "Đã hủy", cancellationToken);

        var avgPerShift = shifts30 > 0 ? Math.Round((decimal)delivered30 / shifts30, 1) : 0m;

        var deliveryMinutes = finished30
            .Where(h => h.TrangThai == DeliveryJourneyState.Succeeded
                && h.ThoiGianHoanThanh.HasValue
                && h.ThoiGianHoanThanh.Value >= h.ThoiGianTiepNhan)
            .Select(h => (decimal)(h.ThoiGianHoanThanh!.Value - h.ThoiGianTiepNhan).TotalMinutes)
            .ToList();
        decimal? avgMinutes = deliveryMinutes.Count > 0 ? Math.Round(deliveryMinutes.Average(), 1) : null;

        var codHeld = await new CodLedgerService(db).HeldAsync(shipperId);
        var codCollected30 = await db.ThanhToans.AsNoTracking()
            .Where(t => t.MaShipper == shipperId
                && t.ThoiGianThanhToan >= from30
                && t.CodCollected != null)
            .SumAsync(t => t.CodCollected ?? 0m, cancellationToken);

        var activeDeliveries = await db.HanhTrinhDonHangs.AsNoTracking()
            .CountAsync(h => h.MaNhanVien == shipperId
                && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai), cancellationToken);

        var activeTransfers = await db.LenhChuyenKhos.AsNoTracking()
            .CountAsync(l => l.MaShipperLienKho == shipperId
                && WarehouseTransferState.ActiveStates.Contains(l.TrangThai), cancellationToken);

        var topAreas = finished30
            .GroupBy(h => ResolveAreaLabel(h.DonHang))
            .Select(g =>
            {
                var dCount = g.Count(x => x.TrangThai == DeliveryJourneyState.Succeeded);
                var fCount = g.Count(x => x.TrangThai == DeliveryJourneyState.Failed);
                var tCount = dCount + fCount;
                return new ShipperAreaStatDto(
                    g.Key,
                    tCount,
                    dCount,
                    fCount,
                    tCount > 0 ? Math.Round(dCount * 100m / tCount, 1) : 0m);
            })
            .OrderByDescending(x => x.TotalJourneys)
            .ThenBy(x => x.AreaName, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

        var tips = BuildTips(
            total7, rate7, total30, rate30, failed30, codHeld, avgPerShift, topAreas);

        return new ShipperInsightsDto(
            shipperId,
            shipperName,
            total7,
            delivered7,
            failed7,
            rate7,
            total30,
            delivered30,
            failed30,
            rate30,
            redelivery30,
            shifts30,
            avgPerShift,
            avgMinutes,
            codHeld,
            codCollected30,
            activeDeliveries,
            activeTransfers,
            topAreas,
            tips,
            now);
    }

    private static string ResolveAreaLabel(DonHang? order)
    {
        if (order == null) return "Chưa phân loại";
        if (!string.IsNullOrWhiteSpace(order.DistrictName) && !string.IsNullOrWhiteSpace(order.ProvinceName))
            return $"{order.DistrictName.Trim()}, {order.ProvinceName.Trim()}";
        if (!string.IsNullOrWhiteSpace(order.ProvinceName))
            return order.ProvinceName.Trim();
        return "Chưa phân loại";
    }

    private static List<string> BuildTips(
        int total7,
        decimal rate7,
        int total30,
        decimal rate30,
        int failed30,
        decimal codHeld,
        decimal avgPerShift,
        IReadOnlyList<ShipperAreaStatDto> topAreas)
    {
        var tips = new List<string>();

        if (codHeld > 0)
        {
            tips.Add($"Bạn đang giữ {codHeld:N0} đ tiền COD chưa nộp. Nên bàn giao COD sớm tại kho để tránh bị chặn khi chốt ca.");
        }

        if (total30 == 0)
        {
            tips.Add("Chưa có hành trình hoàn tất trong 30 ngày qua. Khi bạn hoàn thành các đơn đầu tiên, hệ thống sẽ tự động phân tích tỷ lệ giao thành công theo khu vực.");
            return tips;
        }

        if (total7 >= 3 && rate7 < rate30 - 5m)
        {
            tips.Add($"Tỷ lệ giao thành công 7 ngày gần nhất ({rate7:N1}%) đang thấp hơn mức 30 ngày ({rate30:N1}%). Hãy ưu tiên gọi xác nhận trước cho các đơn có cảnh báo rủi ro trên màn hình Đơn đang giao.");
        }
        else if (rate30 >= 90m)
        {
            tips.Add($"Hiệu suất ổn định ở mức cao ({rate30:N1}% thành công trong 30 ngày, trung bình {avgPerShift:N1} đơn/ca). Tiếp tục duy trì việc đi theo cụm lộ trình gợi ý.");
        }

        var hardArea = topAreas.FirstOrDefault(a => a.TotalJourneys >= 3 && a.SuccessRatePercent < 80m);
        if (hardArea != null)
        {
            tips.Add($"Khu vực {hardArea.AreaName} có tỷ lệ thành công thấp ({hardArea.SuccessRatePercent:N1}% trên {hardArea.TotalJourneys} đơn). Nên gọi khách trước 10–15 phút khi vào tuyến này.");
        }

        if (failed30 >= 3)
        {
            tips.Add($"Có {failed30} lượt giao thất bại trong 30 ngày qua — nhớ hoàn trả hàng tồn thất bại về kho đúng quy định trong mục Điểm danh & bàn giao.");
        }

        if (tips.Count == 0)
        {
            tips.Add("Các chỉ số vận hành của bạn đều trong ngưỡng tốt. Sử dụng gợi ý lộ trình theo cụm trên Đơn đang giao để tiết kiệm thời gian di chuyển.");
        }

        return tips;
    }
}
