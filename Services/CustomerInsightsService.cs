// ============================================================================
// CustomerInsightsService.cs — Tổng hợp chỉ số thống kê đơn hàng, chi phí và phân bổ địa lý cho khách hàng.
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

// Read-only Delivery Risk Hint (Feature 5) & Customer Insights (Feature 6), strictly scoped to MaKhachHang.
public sealed class CustomerInsightsService(ApplicationDbContext db, TimeProvider clock)
{
    private static readonly HashSet<string> TerminalStates = new(StringComparer.Ordinal)
    {
        OrderStateMachine.GiaoThanhCong,
        DeliveryTaskKind.Returned,
        "Đã trả người gửi tại kho",
        "Từ chối tiếp nhận"
    };

    public async Task<Dictionary<string, DeliveryRiskHintDto>> EvaluateRisksForOrdersAsync(
        IReadOnlyList<DonHang> orders,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, DeliveryRiskHintDto>(StringComparer.Ordinal);
        if (orders.Count == 0) return result;

        var activeOrders = orders.Where(o => !TerminalStates.Contains(o.TrangThaiDonHang)).ToList();
        if (activeOrders.Count == 0) return result;

        var provinceFailureRates = await GetProvinceFailureRatesAsync(cancellationToken);
        foreach (var order in activeOrders)
        {
            result[order.MaDonHang] = EvaluateSingleRisk(order, provinceFailureRates);
        }
        return result;
    }

    public async Task<CustomerInsightsDto> GetInsightsAsync(
        string customerId,
        string customerName,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetLocalNow().DateTime;

        var orders = await db.DonHangs.AsNoTracking()
            .Where(d => d.MaKhachHang == customerId)
            .OrderByDescending(d => d.ThoiGianTao)
            .ToListAsync(cancellationToken);

        var codRows = await db.ThanhToans.AsNoTracking()
            .Where(t => t.DonHang != null && t.DonHang.MaKhachHang == customerId && t.CodExpected > 0)
            .Select(t => new { Expected = t.CodExpected ?? 0m, Collected = t.CodCollected ?? 0m })
            .ToListAsync(cancellationToken);

        var total = orders.Count;
        var delivered = orders.Count(o => o.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong);
        var returned = orders.Count(o => o.TrangThaiDonHang is DeliveryTaskKind.Returned or "Đã trả người gửi tại kho");
        var active = orders.Count(o => !TerminalStates.Contains(o.TrangThaiDonHang));
        var redelivered = orders.Count(o => o.SoLanGiaoKhach >= 2);
        var finished = delivered + returned;

        var successRate = finished > 0 ? Math.Round(delivered * 100m / finished, 1) : 0m;
        var returnRate = finished > 0 ? Math.Round(returned * 100m / finished, 1) : 0m;

        var deliveredHours = orders
            .Where(o => o.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong && o.NgayHoanThanh.HasValue && o.NgayHoanThanh.Value >= o.ThoiGianTao)
            .Select(o => (decimal)(o.NgayHoanThanh!.Value - o.ThoiGianTao).TotalHours)
            .ToList();
        decimal? avgHours = deliveredHours.Count > 0 ? Math.Round(deliveredHours.Average(), 1) : null;

        var totalFees = orders.Sum(o => o.PhiChinhThuc ?? o.PhiGiaoHang);
        var feeIncreased = orders.Count(o => o.PhiChinhThuc.HasValue && o.PhiTamTinh.HasValue && o.PhiChinhThuc.Value > o.PhiTamTinh.Value);

        var codExpected = codRows.Sum(x => x.Expected);
        var codCollected = codRows.Sum(x => x.Collected);
        var codRemaining = Math.Max(0m, codExpected - codCollected);

        var topProvinces = orders
            .GroupBy(o => string.IsNullOrWhiteSpace(o.ProvinceName) ? "Chưa phân loại" : o.ProvinceName!.Trim())
            .Select(g =>
            {
                var pDeliv = g.Count(x => x.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong);
                var pRet = g.Count(x => x.TrangThaiDonHang is DeliveryTaskKind.Returned or "Đã trả người gửi tại kho");
                var pFin = pDeliv + pRet;
                var pHours = g
                    .Where(x => x.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong && x.NgayHoanThanh.HasValue && x.NgayHoanThanh.Value >= x.ThoiGianTao)
                    .Select(x => (decimal)(x.NgayHoanThanh!.Value - x.ThoiGianTao).TotalHours)
                    .ToList();
                return new CustomerProvinceStatDto(
                    g.Key,
                    g.Count(),
                    pDeliv,
                    pRet,
                    pFin > 0 ? Math.Round(pDeliv * 100m / pFin, 1) : 0m,
                    pFin > 0 ? Math.Round(pRet * 100m / pFin, 1) : 0m,
                    pHours.Count > 0 ? Math.Round(pHours.Average(), 1) : null);
            })
            .OrderByDescending(x => x.TotalOrders)
            .ThenBy(x => x.ProvinceName)
            .Take(10)
            .ToList();

        var riskMap = await EvaluateRisksForOrdersAsync(orders, cancellationToken);
        var riskyActive = riskMap.Values
            .Where(r => r.RiskLevel != "Thấp")
            .OrderByDescending(r => r.RiskScore)
            .ThenBy(r => r.OrderId)
            .Take(10)
            .ToList();

        var tips = BuildOptimizationTips(total, returnRate, redelivered, feeIncreased, codRemaining, topProvinces, riskyActive);

        return new CustomerInsightsDto(
            customerName,
            total,
            delivered,
            returned,
            active,
            redelivered,
            successRate,
            returnRate,
            avgHours,
            totalFees,
            feeIncreased,
            codExpected,
            codCollected,
            codRemaining,
            topProvinces,
            riskyActive,
            tips,
            now);
    }

    private async Task<Dictionary<string, decimal>> GetProvinceFailureRatesAsync(CancellationToken ct)
    {
        var from180 = clock.GetLocalNow().DateTime.Date.AddDays(-179);
        var rows = await db.DonHangs.AsNoTracking()
            .Where(d => d.ThoiGianTao >= from180
                && !string.IsNullOrWhiteSpace(d.ProvinceCode)
                && (d.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong
                    || d.TrangThaiDonHang == OrderStateMachine.GiaoThatBai
                    || d.TrangThaiDonHang == DeliveryTaskKind.Returned
                    || d.TrangThaiDonHang == "Đã trả người gửi tại kho"))
            .GroupBy(d => d.ProvinceCode!)
            .Select(g => new
            {
                ProvinceCode = g.Key,
                Total = g.Count(),
                FailedOrReturned = g.Count(x => x.TrangThaiDonHang != OrderStateMachine.GiaoThanhCong)
            })
            .Where(x => x.Total >= 5)
            .ToListAsync(ct);

        return rows.ToDictionary(
            x => x.ProvinceCode,
            x => Math.Round(x.FailedOrReturned * 100m / x.Total, 1),
            StringComparer.OrdinalIgnoreCase);
    }

    internal static DeliveryRiskHintDto EvaluateSingleRisk(
        DonHang order,
        IReadOnlyDictionary<string, decimal> provinceFailureRates)
    {
        var score = 0;
        var reasons = new List<string>();
        decimal? provFail = null;

        if (order.SoLanGiaoKhach >= 1 || order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai)
        {
            score += 40;
            reasons.Add($"Đơn đã có {Math.Max(1, order.SoLanGiaoKhach)} lần giao chưa thành công trước đó.");
        }

        if (order.TrangThaiXacNhanPhi == "Chờ xác nhận" || order.TrangThaiDonHang == WarehouseRules.Held)
        {
            score += 35;
            reasons.Add("Đơn đang tạm giữ hoặc chờ xác nhận phí chính thức.");
        }

        if (!string.IsNullOrWhiteSpace(order.ProvinceCode)
            && provinceFailureRates.TryGetValue(order.ProvinceCode, out var rate))
        {
            provFail = rate;
            if (rate >= 15m)
            {
                score += 25;
                reasons.Add($"Khu vực nhận hàng có tỷ lệ giao thất bại/hoàn lịch sử cao ({rate:N1}%).");
            }
        }

        if (order.SoTienCOD >= 1_000_000m)
        {
            score += 15;
            reasons.Add($"Đơn thu hộ COD giá trị cao ({order.SoTienCOD:N0} đ).");
        }

        if (string.IsNullOrWhiteSpace(order.DeliveryNote))
        {
            score += 10;
            if (score >= 25)
                reasons.Add("Chưa có ghi chú khung giờ nhận hàng hoặc số điện thoại dự phòng.");
        }

        if (string.IsNullOrWhiteSpace(order.AddressDetail) || order.AddressDetail.Trim().Length < 8)
        {
            score += 15;
            reasons.Add("Địa chỉ chi tiết khá ngắn, có thể gây khó khăn cho Shipper khi tìm điểm giao.");
        }

        score = Math.Min(100, score);
        var level = score >= 50 ? "Cao" : score >= 25 ? "Trung bình" : "Thấp";
        var action = level == "Cao"
            ? "Nên liên hệ báo trước người nhận giữ máy, xác nhận lại khung giờ nhận hàng và kiểm tra mục Xác nhận phí (nếu có)."
            : level == "Trung bình"
                ? "Nên nhắn trước người nhận chuẩn bị tiền COD/khung giờ nhận để tăng tỷ lệ giao thành công lần đầu."
                : "Đơn hàng có mức rủi ro thấp, theo dõi tiến độ giao bình thường.";

        return new DeliveryRiskHintDto(order.MaDonHang, level, score, provFail, reasons, action);
    }

    private static IReadOnlyList<string> BuildOptimizationTips(
        int total,
        decimal returnRate,
        int redelivered,
        int feeIncreased,
        decimal codRemaining,
        IReadOnlyList<CustomerProvinceStatDto> topProvinces,
        IReadOnlyList<DeliveryRiskHintDto> riskyActive)
    {
        var tips = new List<string>();
        if (total == 0)
        {
            tips.Add("Bạn chưa có đơn hàng nào; hãy tạo đơn đầu tiên với công cụ tách địa chỉ và tư vấn cước phí tự động.");
            return tips;
        }
        if (riskyActive.Count > 0)
            tips.Add($"Có {riskyActive.Count} đơn đang xử lý có rủi ro giao thất bại mức Trung bình/Cao — nên nhắc người nhận giữ máy và xác nhận khung giờ nhận.");
        if (returnRate >= 10m)
            tips.Add($"Tỷ lệ hoàn hàng hiện là {returnRate:N1}% — nên bổ sung ghi chú khung giờ giao và số điện thoại dự phòng khi tạo đơn.");
        if (feeIncreased > 0)
            tips.Add($"Có {feeIncreased} đơn phát sinh tăng cước sau khi kho cân thực tế — hãy cân cả hộp/bao bì và xem cảnh báo bậc cước trên màn hình Tạo đơn.");
        if (codRemaining > 0)
            tips.Add($"Còn {codRemaining:N0} đ tiền COD đang chờ thu/đối soát — theo dõi chi tiết tại mục COD của tôi.");
        var worstProv = topProvinces.Where(p => p.DeliveredOrders + p.ReturnedOrders >= 3 && p.ReturnRate >= 15m)
            .OrderByDescending(p => p.ReturnRate).FirstOrDefault();
        if (worstProv is not null)
            tips.Add($"Khu vực {worstProv.ProvinceName} có tỷ lệ hoàn cao ({worstProv.ReturnRate:N1}%) — nên xác nhận đơn kỹ trước khi gửi tới tuyến này.");
        if (redelivered > 0 && tips.Count < 4)
            tips.Add($"Có {redelivered} đơn phải giao từ lần thứ 2 trở lên — xác nhận lịch hẹn trước giúp rút ngắn thời gian nhận hàng.");
        if (tips.Count == 0)
            tips.Add("Hiệu suất gửi hàng của bạn đang rất ổn định với tỷ lệ hoàn và chênh lệch phí thấp.");
        return tips;
    }
}
