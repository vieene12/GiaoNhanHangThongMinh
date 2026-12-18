// ============================================================================
// SmartFeeAdvisorService.cs — Phân tích và tư vấn tối ưu cước phí, khối lượng quy đổi cho Khách hàng.
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

// Read-only Smart Fee & Weight Advisor grounded in historical inspected orders and ShippingFeeService brackets.
public sealed class SmartFeeAdvisorService(ApplicationDbContext db)
{
    private static readonly decimal[] StandardBracketsKg = [0.1m, 0.25m, 0.5m, 1.0m, 1.5m, 2.0m];

    public async Task<SmartFeeAdviceDto> AdviseAsync(
        string? customerId,
        string? senderAddress,
        string? receiverAddress,
        decimal declaredWeightKg,
        CancellationToken cancellationToken = default)
    {
        var safeSender = string.IsNullOrWhiteSpace(senderAddress) ? "TP. Hồ Chí Minh" : senderAddress.Trim();
        var safeReceiver = string.IsNullOrWhiteSpace(receiverAddress) ? "TP. Hồ Chí Minh" : receiverAddress.Trim();

        if (declaredWeightKg <= 0 || declaredWeightKg > 10_000m)
        {
            return new SmartFeeAdviceDto(
                declaredWeightKg, 0m, 0m, 0m, 0m, null, "Trung bình", false, true, 0, 1.00m, 0m,
                ["Khối lượng khai báo phải lớn hơn 0 kg và không vượt quá 10.000 kg."],
                "Vui lòng nhập khối lượng hợp lệ của hàng hóa (bao gồm cả bao bì đóng gói).",
                "Kiểm tra điều kiện đầu vào biểu phí SDMS.");
        }

        var provisionalFee = ShippingFeeService.Calculate(safeSender, safeReceiver, declaredWeightKg);

        // Query historical inspected orders (prefer customer history if >= 5 orders, else system-wide).
        var customerRows = string.IsNullOrWhiteSpace(customerId)
            ? []
            : await db.DonHangs.AsNoTracking()
                .Where(d => d.MaKhachHang == customerId
                    && d.KhoiLuongKhaiBao > 0
                    && d.KhoiLuongThucTe != null
                    && d.KhoiLuongThucTe > 0)
                .Select(d => new WeightHistoryRow(
                    d.KhoiLuongKhaiBao!.Value,
                    d.KhoiLuongThucTe!.Value,
                    d.PhiTamTinh ?? d.PhiGiaoHang,
                    d.PhiChinhThuc ?? d.PhiGiaoHang))
                .ToListAsync(cancellationToken);

        List<WeightHistoryRow> sample;
        string scopeText;
        if (customerRows.Count >= 5)
        {
            sample = customerRows;
            scopeText = $"lịch sử kiểm định của tài khoản ({customerRows.Count} đơn)";
        }
        else
        {
            sample = await db.DonHangs.AsNoTracking()
                .Where(d => d.KhoiLuongKhaiBao > 0
                    && d.KhoiLuongThucTe != null
                    && d.KhoiLuongThucTe > 0)
                .Select(d => new WeightHistoryRow(
                    d.KhoiLuongKhaiBao!.Value,
                    d.KhoiLuongThucTe!.Value,
                    d.PhiTamTinh ?? d.PhiGiaoHang,
                    d.PhiChinhThuc ?? d.PhiGiaoHang))
                .ToListAsync(cancellationToken);
            scopeText = sample.Count > 0
                ? $"lịch sử kiểm định toàn hệ thống ({sample.Count} đơn)"
                : "biểu phí chuẩn SDMS (chưa có dữ liệu kiểm định lịch sử)";
        }

        var avgRatio = sample.Count > 0
            ? Math.Round(sample.Average(x => x.ActualKg / x.DeclaredKg), 3, MidpointRounding.AwayFromZero)
            : 1.000m;
        var feeIncreaseRate = sample.Count > 0
            ? Math.Round(sample.Count(x => x.OfficialFee > x.ProvisionalFee) * 100m / sample.Count, 1, MidpointRounding.AwayFromZero)
            : 0m;

        var estimatedActualKg = Math.Round(declaredWeightKg * Math.Max(1.0m, avgRatio), 2, MidpointRounding.AwayFromZero);
        var estimatedFeeByHistory = ShippingFeeService.Calculate(safeSender, safeReceiver, estimatedActualKg);

        // Check proximity to tariff bracket boundary (packaging buffer of ~10% or +0.05 kg).
        var currentBracket = GetCurrentBracketCeilingKg(declaredWeightKg);
        var isNearBoundary = currentBracket.HasValue
            && (currentBracket.Value - declaredWeightKg) <= Math.Max(0.05m, currentBracket.Value * 0.08m);

        var packagingTestWeight = Math.Round(Math.Max(estimatedActualKg, declaredWeightKg + Math.Max(0.05m, declaredWeightKg * 0.05m)), 2, MidpointRounding.AwayFromZero);
        var nextBracketFee = ShippingFeeService.Calculate(safeSender, safeReceiver, packagingTestWeight);
        var potentialFee = Math.Max(estimatedFeeByHistory, isNearBoundary ? nextBracketFee : provisionalFee);
        var feeDelta = Math.Max(0m, potentialFee - provisionalFee);

        // Check if declared weight is an outlier compared to historical actual weights (P10..P95).
        var isOutlier = false;
        string? outlierWarning = null;
        if (sample.Count >= 10)
        {
            var sortedActual = sample.Select(x => (double)x.ActualKg).OrderBy(x => x).ToList();
            var p05 = (decimal)SmartEtaService.Percentile(sortedActual, 0.05);
            var p95 = (decimal)SmartEtaService.Percentile(sortedActual, 0.95);
            if (declaredWeightKg < Math.Max(0.05m, p05 * 0.5m))
            {
                isOutlier = true;
                outlierWarning = $"Khối lượng khai báo ({declaredWeightKg:N2} kg) thấp bất thường so với mặt bằng kiểm định ({p05:N2} – {p95:N2} kg), dễ bị tăng cước khi kho cân thực tế.";
            }
            else if (declaredWeightKg > Math.Max(20m, p95 * 3m))
            {
                isOutlier = true;
                outlierWarning = $"Khối lượng khai báo ({declaredWeightKg:N2} kg) cao bất thường so với lịch sử ({p05:N2} – {p95:N2} kg); hãy kiểm tra đơn vị gram/kg để tránh tính dư cước.";
            }
        }

        var warnings = new List<string>();
        if (isNearBoundary && feeDelta > 0 && currentBracket.HasValue)
        {
            warnings.Add($"Khối lượng {declaredWeightKg:N2} kg nằm sát ngưỡng bậc cước {currentBracket.Value:N2} kg; nếu tính cả bao bì vượt ngưỡng này, cước sẽ tăng thêm +{feeDelta:N0} đ (lên {potentialFee:N0} đ) và cần xác nhận tại mục Xác nhận phí.");
        }
        if (avgRatio >= 1.05m && estimatedFeeByHistory > provisionalFee)
        {
            warnings.Add($"Lịch sử cho thấy khối lượng thực tế trung bình cao hơn khai báo {(avgRatio - 1m) * 100m:N1}%, có nguy cơ phát sinh phụ phí khi kho kiểm định.");
        }
        if (outlierWarning is not null)
        {
            warnings.Add(outlierWarning);
        }

        var riskLevel = (isOutlier || (isNearBoundary && feeDelta >= 10000m) || (avgRatio >= 1.10m && feeDelta > 0))
            ? "Cao"
            : (warnings.Count > 0 || feeIncreaseRate >= 15m)
                ? "Trung bình"
                : "Thấp";

        var recommendation = riskLevel == "Thấp"
            ? "Khối lượng khai báo nằm trong vùng an toàn; nên cân cả hộp/túi đóng gói để giữ nguyên mức cước tạm tính."
            : "Nên cân chính xác kiện hàng sau khi đóng gói hoàn chỉnh trước khi gửi để tránh phát sinh chênh lệch phí phải xác nhận lại.";

        var basis = $"Tính theo {scopeText}: hệ số thực tế/khai báo = {avgRatio:N3}x, tỷ lệ đơn tăng phí = {feeIncreaseRate:N1}%.";

        return new SmartFeeAdviceDto(
            declaredWeightKg,
            provisionalFee,
            estimatedActualKg,
            potentialFee,
            feeDelta,
            currentBracket,
            riskLevel,
            isNearBoundary,
            isOutlier,
            sample.Count,
            avgRatio,
            feeIncreaseRate,
            warnings,
            recommendation,
            basis);
    }

    internal static decimal? GetCurrentBracketCeilingKg(decimal weightKg)
    {
        if (weightKg <= 0) return null;
        foreach (var b in StandardBracketsKg)
        {
            if (weightKg <= b) return b;
        }
        return Math.Ceiling(weightKg * 2m) / 2m;
    }

    private sealed record WeightHistoryRow(decimal DeclaredKg, decimal ActualKg, decimal ProvisionalFee, decimal OfficialFee);
}
