// ============================================================================
// ShipperRouteAdvisorService.cs — AI sắp xếp thứ tự giao hàng theo cụm địa lý & ưu tiên và cảnh báo đơn khó giao (chỉ đọc).
// ============================================================================

using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

// Strictly read-only advisor for Shipper/MyDeliveries (no DB writes, no N+1 queries).
public sealed class ShipperRouteAdvisorService(ApplicationDbContext db, TimeProvider clock)
{
    private static readonly string[] UrgentNoteKeywords =
    [
        "gap", "khan", "sang", "trua", "chieu", "gio hanh chinh",
        "hanh chinh", "truoc ", "hen", "can gap", "giao ngay"
    ];

    public async Task<ShipperRoutePlanDto> BuildPlanAsync(
        IReadOnlyList<HanhTrinhDonHang> deliveries,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetLocalNow().DateTime;
        if (deliveries.Count == 0)
        {
            return new ShipperRoutePlanDto(
                0,
                0,
                0,
                0,
                0,
                Array.Empty<ShipperStopAdviceDto>(),
                new Dictionary<string, ShipperStopAdviceDto>(StringComparer.Ordinal),
                "Chưa có đơn hàng hoạt động để lập lộ trình.",
                now);
        }

        var provinceCodes = deliveries
            .Select(d => d.DonHang?.ProvinceCode)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var provinceFailureRates = provinceCodes.Count > 0
            ? await GetProvinceFailureRatesAsync(provinceCodes, cancellationToken)
            : new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        return BuildPlanCore(deliveries, provinceFailureRates, now);
    }

    private async Task<Dictionary<string, decimal>> GetProvinceFailureRatesAsync(
        IReadOnlyList<string> provinceCodes,
        CancellationToken ct)
    {
        var from180 = clock.GetLocalNow().DateTime.Date.AddDays(-179);
        var rows = await db.DonHangs.AsNoTracking()
            .Where(d => d.ThoiGianTao >= from180
                && d.ProvinceCode != null
                && provinceCodes.Contains(d.ProvinceCode)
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

    internal static ShipperRoutePlanDto BuildPlanCore(
        IReadOnlyList<HanhTrinhDonHang> deliveries,
        IReadOnlyDictionary<string, decimal> provinceFailureRates,
        DateTime generatedAt)
    {
        if (deliveries.Count == 0)
        {
            return new ShipperRoutePlanDto(
                0,
                0,
                0,
                0,
                0,
                Array.Empty<ShipperStopAdviceDto>(),
                new Dictionary<string, ShipperStopAdviceDto>(StringComparer.Ordinal),
                "Chưa có đơn hàng hoạt động để lập lộ trình.",
                generatedAt);
        }

        var scored = deliveries.Select(item => EvaluateStop(item, provinceFailureRates)).ToList();

        // Group stops by geographic cluster; prioritize clusters with urgent/high-priority stops,
        // then denser clusters to minimize travel hops.
        var orderedClusters = scored
            .GroupBy(s => s.ClusterKey, StringComparer.Ordinal)
            .OrderByDescending(g => g.Max(x => x.PriorityScore))
            .ThenByDescending(g => g.Count())
            .ThenBy(g => g.Min(x => x.ReceivedAt))
            .ThenBy(g => g.First().ClusterLabel, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var orderedStops = new List<ShipperStopAdviceDto>(scored.Count);
        var byJourney = new Dictionary<string, ShipperStopAdviceDto>(scored.Count, StringComparer.Ordinal);
        var stopIndex = 1;

        foreach (var cluster in orderedClusters)
        {
            var stopsInCluster = cluster
                .OrderByDescending(x => x.PriorityScore)
                .ThenByDescending(x => x.RiskScore)
                .ThenBy(x => x.ReceivedAt)
                .ThenBy(x => x.OrderId, StringComparer.Ordinal)
                .ToList();

            foreach (var s in stopsInCluster)
            {
                var dto = new ShipperStopAdviceDto(
                    s.JourneyId,
                    s.OrderId,
                    stopIndex++,
                    s.ClusterKey,
                    s.ClusterLabel,
                    s.PriorityScore,
                    s.PriorityScore >= 35 ? "Ưu tiên cao" : "Bình thường",
                    s.PriorityReasons,
                    s.RiskLevel,
                    s.RiskScore,
                    s.RiskReasons,
                    s.SuggestedAction,
                    s.IsReturnTask,
                    s.CodAmount,
                    s.TargetAddress);

                orderedStops.Add(dto);
                byJourney[dto.JourneyId] = dto;
            }
        }

        var clusterCount = orderedClusters.Count;
        var highRiskCount = orderedStops.Count(s => s.RiskLevel == "Cao");
        var mediumRiskCount = orderedStops.Count(s => s.RiskLevel == "Trung bình");
        var urgentCount = orderedStops.Count(s => s.PriorityScore >= 35);

        var summary = $"Đã gom {orderedStops.Count} điểm giao thành {clusterCount} cụm khu vực"
            + (urgentCount > 0 ? $", {urgentCount} đơn ưu tiên cao" : string.Empty)
            + (highRiskCount > 0 ? $", {highRiskCount} đơn rủi ro cao nên gọi trước." : ".");

        return new ShipperRoutePlanDto(
            orderedStops.Count,
            clusterCount,
            highRiskCount,
            mediumRiskCount,
            urgentCount,
            orderedStops,
            byJourney,
            summary,
            generatedAt);
    }

    private static ScoredStop EvaluateStop(
        HanhTrinhDonHang journey,
        IReadOnlyDictionary<string, decimal> provinceFailureRates)
    {
        var order = journey.DonHang;
        var isReturn = DeliveryTaskKind.IsReturn(journey);
        var targetAddress = isReturn
            ? (order?.DiaChiHoanNguoiGui ?? order?.DiaChiNguoiNhan ?? "Chưa rõ địa chỉ hoàn")
            : (order?.DiaChiNguoiNhan ?? "Chưa rõ địa chỉ giao");

        var (clusterKey, clusterLabel) = ResolveCluster(order, isReturn, targetAddress);

        var priorityScore = 0;
        var priorityReasons = new List<string>();
        var riskScore = 0;
        var riskReasons = new List<string>();

        if (order != null)
        {
            if (order.SoLanGiaoKhach >= 1 || order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai)
            {
                var attempts = Math.Max(1, order.SoLanGiaoKhach);
                priorityScore += 35;
                priorityReasons.Add($"Giao lại (đã thất bại {attempts} lần)");

                riskScore += 40;
                riskReasons.Add($"Đã có {attempts} lần giao chưa thành công trước đó.");
            }

            if (HasUrgentDeliveryNote(order.DeliveryNote))
            {
                priorityScore += 25;
                priorityReasons.Add("Có ghi chú khung giờ / giao gấp");
            }

            if (order.SoTienCOD >= 1_000_000m)
            {
                priorityScore += 20;
                priorityReasons.Add($"COD cao ({order.SoTienCOD:N0} đ)");

                riskScore += 20;
                riskReasons.Add($"Thu hộ COD giá trị cao ({order.SoTienCOD:N0} đ).");
            }

            if (isReturn)
            {
                priorityScore += 15;
                priorityReasons.Add("Đơn hoàn trả người gửi");

                riskScore += 10;
                riskReasons.Add("Đơn hoàn trả, cần xác nhận người gửi có mặt.");
            }

            if (!string.IsNullOrWhiteSpace(order.ProvinceCode)
                && provinceFailureRates.TryGetValue(order.ProvinceCode.Trim(), out var rate)
                && rate >= 15m)
            {
                riskScore += 25;
                riskReasons.Add($"Khu vực có tỷ lệ giao thất bại/hoàn lịch sử cao ({rate:N1}%).");
            }

            if (string.IsNullOrWhiteSpace(order.DeliveryNote))
            {
                riskScore += 10;
                if (riskScore >= 25)
                    riskReasons.Add("Chưa có ghi chú khung giờ nhận hàng.");
            }

            if (!isReturn && (string.IsNullOrWhiteSpace(order.AddressDetail) || order.AddressDetail.Trim().Length < 8))
            {
                riskScore += 15;
                riskReasons.Add("Địa chỉ chi tiết khá ngắn, cần gọi hỏi rõ số nhà/hẻm.");
            }
        }

        priorityScore = Math.Min(100, priorityScore);
        riskScore = Math.Min(100, riskScore);

        var riskLevel = riskScore >= 50 ? "Cao" : riskScore >= 25 ? "Trung bình" : "Thấp";
        var suggestedAction = riskLevel switch
        {
            "Cao" => "Gọi xác nhận trước khi xuất phát; nhắc khách giữ máy và chuẩn bị tiền COD (nếu có).",
            "Trung bình" => "Nên gọi trước 10–15 phút để tránh giao trùng giờ khách vắng mặt.",
            _ => "Giao theo đúng thứ tự cụm lộ trình gợi ý."
        };

        return new ScoredStop(
            journey.MaHanhTrinh,
            journey.MaDonHang,
            clusterKey,
            clusterLabel,
            priorityScore,
            priorityReasons,
            riskLevel,
            riskScore,
            riskReasons,
            suggestedAction,
            isReturn,
            order?.SoTienCOD ?? 0m,
            targetAddress,
            journey.ThoiGianTiepNhan);
    }

    private static (string Key, string Label) ResolveCluster(DonHang? order, bool isReturn, string targetAddress)
    {
        if (!isReturn && order != null)
        {
            var ward = order.WardName?.Trim();
            var district = order.DistrictName?.Trim();
            var province = order.ProvinceName?.Trim();

            if (!string.IsNullOrWhiteSpace(ward) && !string.IsNullOrWhiteSpace(district))
            {
                var label = $"{ward} · {district}";
                var key = NormalizeKey($"{province}|{district}|{ward}");
                return (key, label);
            }

            if (!string.IsNullOrWhiteSpace(district) && !string.IsNullOrWhiteSpace(province))
            {
                var label = $"{district} · {province}";
                var key = NormalizeKey($"{province}|{district}");
                return (key, label);
            }

            if (!string.IsNullOrWhiteSpace(province))
            {
                return (NormalizeKey(province), province);
            }
        }

        // Fallback: take the last 2 comma-separated parts of the address (usually District, Province)
        var parts = targetAddress
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.Length > 0)
            .ToArray();

        if (parts.Length >= 2)
        {
            var label = $"{parts[^2]} · {parts[^1]}";
            return (NormalizeKey(label), label);
        }

        if (parts.Length == 1)
        {
            return (NormalizeKey(parts[0]), parts[0]);
        }

        return ("khac", "Khu vực khác");
    }

    private static bool HasUrgentDeliveryNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return false;
        var normalized = NormalizeKey(note);
        foreach (var kw in UrgentNoteKeywords)
        {
            if (normalized.Contains(kw, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    internal static string NormalizeKey(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var formD = input.Trim().ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private sealed record ScoredStop(
        string JourneyId,
        string OrderId,
        string ClusterKey,
        string ClusterLabel,
        int PriorityScore,
        IReadOnlyList<string> PriorityReasons,
        string RiskLevel,
        int RiskScore,
        IReadOnlyList<string> RiskReasons,
        string SuggestedAction,
        bool IsReturnTask,
        decimal CodAmount,
        string TargetAddress,
        DateTime ReceivedAt);
}
