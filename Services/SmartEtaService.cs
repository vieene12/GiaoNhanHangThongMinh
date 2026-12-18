// ============================================================================
// SmartEtaService.cs — Dự báo thời gian giao hàng dự kiến (ETA) theo khoảng cách vùng và lịch sử vận hành.
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

// Read-only Smart ETA estimator grounded in historical delivered durations and current warehouse load.
public sealed class SmartEtaService(ApplicationDbContext db, TimeProvider clock)
{
    private static readonly HashSet<string> TerminalStates = new(StringComparer.Ordinal)
    {
        OrderStateMachine.GiaoThanhCong,
        DeliveryTaskKind.Returned,
        "Đã trả người gửi tại kho",
        "Từ chối tiếp nhận"
    };

    public async Task<Dictionary<string, SmartEtaDto>> EstimateForOrdersAsync(
        IReadOnlyList<DonHang> orders,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, SmartEtaDto>(StringComparer.Ordinal);
        if (orders.Count == 0) return result;

        var now = clock.GetLocalNow().DateTime;
        var today = DateOnly.FromDateTime(now);
        var from180 = today.AddDays(-179).ToDateTime(TimeOnly.MinValue);

        // 1. Historical delivered durations (hours) over last 180 days (single query).
        var historyRows = await db.DonHangs.AsNoTracking()
            .Where(d => d.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong
                && d.NgayHoanThanh != null
                && d.ThoiGianTao >= from180
                && d.NgayHoanThanh >= d.ThoiGianTao)
            .Select(d => new { d.ProvinceCode, d.ProvinceName, d.ThoiGianTao, CompletedAt = d.NgayHoanThanh!.Value })
            .ToListAsync(cancellationToken);

        var allHours = historyRows
            .Select(x => (x.CompletedAt - x.ThoiGianTao).TotalHours)
            .OrderBy(x => x)
            .ToList();
        var hoursByProvince = historyRows
            .Where(x => !string.IsNullOrWhiteSpace(x.ProvinceCode))
            .GroupBy(x => x.ProvinceCode!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => (x.CompletedAt - x.ThoiGianTao).TotalHours).OrderBy(x => x).ToList(),
                StringComparer.OrdinalIgnoreCase);

        // 2. Current warehouse location of the requested orders (single query).
        var orderIds = orders.Select(o => o.MaDonHang).Distinct().ToList();
        var stockByOrder = await db.TonKhos.AsNoTracking()
            .Where(t => orderIds.Contains(t.MaDonHang) && (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock))
            .GroupBy(t => t.MaDonHang)
            .Select(g => new { OrderId = g.Key, WarehouseId = g.Select(x => x.MaKhoHang).First() })
            .ToDictionaryAsync(x => x.OrderId, x => x.WarehouseId, cancellationToken);

        // 3. Warehouse load ratios (single query for active warehouses).
        var warehouses = await db.KhoHangs.AsNoTracking()
            .Where(k => k.TrangThai == "Hoạt động")
            .Select(k => new { k.MaKhoHang, k.TenKho, k.SucChuaKho })
            .ToListAsync(cancellationToken);
        var occupiedByWh = await db.TonKhos.AsNoTracking()
            .Where(t => t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock)
            .GroupBy(t => t.MaKhoHang)
            .Select(g => new { WarehouseId = g.Key, Packages = g.Sum(t => t.SoLuongKienHang) })
            .ToDictionaryAsync(x => x.WarehouseId, x => x.Packages, cancellationToken);

        var highLoadWh = warehouses
            .Where(w => w.SucChuaKho > 0 && occupiedByWh.GetValueOrDefault(w.MaKhoHang) * 100m / w.SucChuaKho >= 90m)
            .ToDictionary(
                w => w.MaKhoHang,
                w => (w.TenKho, Pct: Math.Round(occupiedByWh.GetValueOrDefault(w.MaKhoHang) * 100m / w.SucChuaKho, 1)),
                StringComparer.Ordinal);

        foreach (var order in orders)
        {
            result[order.MaDonHang] = EstimateSingle(order, now, today, allHours, hoursByProvince, stockByOrder, highLoadWh);
        }

        return result;
    }

    public async Task<SmartEtaDto> EstimateForOrderAsync(DonHang order, CancellationToken cancellationToken = default)
    {
        var map = await EstimateForOrdersAsync([order], cancellationToken);
        return map[order.MaDonHang];
    }

    private static SmartEtaDto EstimateSingle(
        DonHang order,
        DateTime now,
        DateOnly today,
        List<double> allHours,
        Dictionary<string, List<double>> hoursByProvince,
        Dictionary<string, string> stockByOrder,
        Dictionary<string, (string TenKho, decimal Pct)> highLoadWh)
    {
        if (TerminalStates.Contains(order.TrangThaiDonHang))
        {
            var doneDate = order.NgayHoanThanh.HasValue ? DateOnly.FromDateTime(order.NgayHoanThanh.Value) : (DateOnly?)null;
            return new SmartEtaDto(order.MaDonHang, "Đã kết thúc", doneDate, doneDate, true, false, false, 0,
                $"Đơn đã ở trạng thái kết thúc ({order.TrangThaiDonHang}).");
        }

        if (order.TrangThaiXacNhanPhi == "Chờ xác nhận")
        {
            return new SmartEtaDto(order.MaDonHang, "Tạm dừng ETA (chờ xác nhận phí)", null, null, false, true, false, 0,
                "Đơn đang chờ khách hàng xác nhận phí chính thức tại mục Xác nhận phí.");
        }

        if (order.TrangThaiDonHang == WarehouseRules.Held || order.TrangThaiDonHang == OrderStateMachine.SuCoChuyenKho)
        {
            return new SmartEtaDto(order.MaDonHang, "Tạm dừng ETA (đang kiểm định / xử lý)", null, null, false, true, false, 0,
                $"Đơn đang ở trạng thái \"{order.TrangThaiDonHang}\", ETA sẽ cập nhật lại sau khi kho hoàn tất xử lý.");
        }

        var isHighLoad = false;
        string? highLoadNote = null;
        if (stockByOrder.TryGetValue(order.MaDonHang, out var whId) && highLoadWh.TryGetValue(whId, out var loadInfo))
        {
            isHighLoad = true;
            highLoadNote = $"cộng 1 ngày dự phòng do kho {loadInfo.TenKho} đang cao điểm ({loadInfo.Pct:N1}% sức chứa)";
        }

        // Fast path when order is already out for delivery or ready for pickup.
        if (order.TrangThaiDonHang is OrderStateMachine.DangGiaoHang or OrderStateMachine.ChoXuatPhat or OrderStateMachine.ChoShipperNhan)
        {
            var fastMaxDays = isHighLoad ? 2 : 1;
            var label = fastMaxDays == 1 ? "Trong ngày – 1 ngày" : "Trong ngày – 2 ngày";
            var basis = $"Đơn đang ở bước \"{order.TrangThaiDonHang}\"" + (highLoadNote is null ? "." : $"; {highLoadNote}.");
            return new SmartEtaDto(order.MaDonHang, label, today, today.AddDays(fastMaxDays), false, false, isHighLoad, allHours.Count, basis);
        }

        if (allHours.Count == 0)
        {
            return new SmartEtaDto(order.MaDonHang, "Chưa đủ dữ liệu lịch sử", null, null, false, false, isHighLoad, 0,
                "Hệ thống chưa có đủ đơn giao thành công trong 180 ngày qua để tính trung vị thời gian giao.");
        }

        List<double> sample = allHours;
        var scopeLabel = $"toàn hệ thống ({allHours.Count} đơn)";
        if (!string.IsNullOrWhiteSpace(order.ProvinceCode)
            && hoursByProvince.TryGetValue(order.ProvinceCode, out var provHours)
            && provHours.Count >= 5)
        {
            sample = provHours;
            scopeLabel = $"tỉnh {order.ProvinceName ?? order.ProvinceCode} ({provHours.Count} đơn)";
        }

        var medianHours = Percentile(sample, 0.50);
        var p75Hours = Percentile(sample, 0.75);
        var congestionDays = isHighLoad ? 1 : 0;

        var baseMinDays = Math.Max(0, (int)Math.Floor(medianHours / 24.0));
        var baseMaxDays = Math.Max(baseMinDays + 1, (int)Math.Ceiling(p75Hours / 24.0));

        if (order.TrangThaiDonHang is OrderStateMachine.ChoChuyenKho or OrderStateMachine.DangChuyenKho)
        {
            baseMinDays = Math.Max(1, baseMinDays);
            baseMaxDays = Math.Max(baseMinDays + 1, baseMaxDays);
        }

        var minDays = baseMinDays + congestionDays;
        var maxDays = baseMaxDays + congestionDays;
        var etaLabel = minDays == 0 ? $"Trong ngày – {maxDays} ngày" : $"{minDays} – {maxDays} ngày";
        var basisText = $"Dựa trên trung vị lịch sử {scopeLabel} ({medianHours:N1} giờ, P75: {p75Hours:N1} giờ)"
            + (highLoadNote is null ? "." : $"; {highLoadNote}.");

        return new SmartEtaDto(
            order.MaDonHang,
            etaLabel,
            today.AddDays(minDays),
            today.AddDays(maxDays),
            false,
            false,
            isHighLoad,
            sample.Count,
            basisText);
    }

    internal static double Percentile(IReadOnlyList<double> sorted, double p)
    {
        if (sorted.Count == 0) return 0;
        if (sorted.Count == 1) return sorted[0];
        var index = p * (sorted.Count - 1);
        var low = (int)Math.Floor(index);
        var high = (int)Math.Ceiling(index);
        if (low == high) return sorted[low];
        return sorted[low] + (sorted[high] - sorted[low]) * (index - low);
    }
}
