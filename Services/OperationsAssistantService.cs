// ============================================================================
// OperationsAssistantService.cs — Bộ phân tích câu hỏi tự nhiên cho Trợ lý AI Vận hành (Admin).
// ============================================================================

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public static class AssistantIntent
{
    public const string Overview63Warehouses = "Overview63Warehouses";
    public const string WarehouseDetail = "WarehouseDetail";
    public const string PendingTransfers = "PendingTransfers";
    public const string AnomaliesAndAlerts = "AnomaliesAndAlerts";
    public const string DeliveryPerformance = "DeliveryPerformance";
    public const string ShipperProductivity = "ShipperProductivity";
    public const string Recommendations = "Recommendations";
    public const string MutationRefused = "MutationRefused";
    public const string ClarificationNeeded = "ClarificationNeeded";
}

// Strictly read-only assistant grounded in Module 1, 2, 3 and AsNoTracking SQL Server queries.
public sealed class OperationsAssistantService(
    ApplicationDbContext db,
    DemandForecastService forecastService,
    OperationsAnalyticsService analyticsService,
    TimeProvider clock)
{
    private static readonly Regex ExplicitWarehouseCodePattern =
        new(@"\b(?:dmo)?k\d{2,4}\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static IReadOnlyList<string> DefaultSuggestedQuestions { get; } =
    [
        "Tổng hợp tình trạng 63 kho hiện tại",
        "Kho nào đang quá tải và đề xuất điều chuyển đang chờ xử lý?",
        "Giải thích các cảnh báo và bất thường vận hành",
        "Phân tích hiệu suất giao nhận 30 ngày qua",
        "Đánh giá năng suất Shipper hiện tại",
        "Khuyến nghị cải thiện vận hành ưu tiên",
        "Tình trạng kho DMOK01 như thế nào?"
    ];

    public async Task<AssistantAnswerDto> AskAsync(
        string? question,
        int? rangeDays = null,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetLocalNow().DateTime;
        var today = DateOnly.FromDateTime(now);
        var rawQuestion = (question ?? string.Empty).Trim();
        var normalized = NormalizeVietnamese(rawQuestion);
        var days = ExtractRangeDays(normalized) ?? (rangeDays is 7 or 30 or 90 or 365 ? rangeDays.Value : OperationsAnalyticsService.DefaultRangeDays);
        var fromDate = today.AddDays(-(days - 1));
        var windowText = $"{fromDate:dd/MM/yyyy} – {today:dd/MM/yyyy} ({days} ngày)";

        if (string.IsNullOrWhiteSpace(rawQuestion))
        {
            return BuildClarification(rawQuestion, now, fromDate, today, days,
                "Vui lòng nhập câu hỏi về tình hình kho, dự báo quá tải, đề xuất điều chuyển, hiệu suất giao nhận, năng suất Shipper hoặc cảnh báo bất thường.");
        }

        // 1. Refuse any request to mutate business state or act on Admin's behalf (zero DB writes).
        if (IsMutationRequest(normalized))
        {
            return new AssistantAnswerDto(
                rawQuestion,
                AssistantIntent.MutationRefused,
                "Từ chối thao tác ghi dữ liệu",
                IsClarification: false,
                IsMutationRefused: true,
                now,
                fromDate,
                today,
                days,
                "Trợ lý vận hành chỉ có quyền đọc và phân tích dữ liệu; hệ thống không tự tạo lệnh chuyển kho, không tự phê duyệt/từ chối và không thay đổi dữ liệu thay Admin.",
                [
                    "Mọi thao tác phê duyệt điều chuyển phải do Admin trực tiếp thực hiện có xác thực phiên và kiểm tra ca Shipper.",
                    "Bạn có thể mở trực tiếp màn hình tương ứng bên dưới để kiểm tra và xác nhận thao tác."
                ],
                [
                    new("Chính sách bảo mật Module 4", "Chế độ truy cập", "Read-only (không gọi SaveChanges)", windowText)
                ],
                [
                    new("Mở Dự báo & Điều chuyển (Module 2)", "DemandForecast", "Index"),
                    new("Mở Quản lý chuyển kho", "Admin", "WarehouseTransfers"),
                    new("Mở Phân tích hiệu suất (Module 3)", "OperationsAnalytics", "Index")
                ],
                DefaultSuggestedQuestions.Take(3).ToList());
        }

        // 2. Check if user referenced a specific warehouse (by code or province/name).
        var warehouseMatch = await TryMatchWarehouseAsync(normalized, cancellationToken);
        if (warehouseMatch.ExplicitCodeNotFound is not null)
        {
            return BuildClarification(rawQuestion, now, fromDate, today, days,
                $"Không tìm thấy mã kho '{warehouseMatch.ExplicitCodeNotFound}' trong danh mục KhoHang. Vui lòng kiểm tra lại mã kho (ví dụ: DMOK01, DMOK32, DMOK50) hoặc hỏi tổng quan 63 kho.");
        }

        if (warehouseMatch.Warehouse is not null)
        {
            return await AnswerWarehouseDetailAsync(rawQuestion, warehouseMatch.Warehouse, now, fromDate, today, days, windowText, cancellationToken);
        }

        // 3. Route to operational intents (only executing the services required for each intent).
        var intent = ClassifyIntent(normalized);
        return intent switch
        {
            AssistantIntent.PendingTransfers => await AnswerPendingTransfersAsync(rawQuestion, now, fromDate, today, days, windowText, cancellationToken),
            AssistantIntent.AnomaliesAndAlerts => await AnswerAnomaliesAsync(rawQuestion, now, fromDate, today, days, windowText, cancellationToken),
            AssistantIntent.DeliveryPerformance => await AnswerDeliveryPerformanceAsync(rawQuestion, now, fromDate, today, days, windowText, cancellationToken),
            AssistantIntent.ShipperProductivity => await AnswerShipperProductivityAsync(rawQuestion, now, fromDate, today, days, windowText, cancellationToken),
            AssistantIntent.Recommendations => await AnswerRecommendationsAsync(rawQuestion, now, fromDate, today, days, windowText, cancellationToken),
            AssistantIntent.Overview63Warehouses => await AnswerOverview63Async(rawQuestion, now, fromDate, today, days, windowText, cancellationToken),
            _ => BuildClarification(rawQuestion, now, fromDate, today, days,
                "Chưa nhận diện được ý định vận hành hoặc tên/mã kho cụ thể từ câu hỏi. Để tránh suy đoán số liệu, vui lòng hỏi rõ hơn theo một trong các chủ đề gợi ý bên dưới.")
        };
    }

    private async Task<AssistantAnswerDto> AnswerOverview63Async(
        string question, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string windowText, CancellationToken ct)
    {
        var analytics = await analyticsService.AnalyzeAsync(rangeDays: days, cancellationToken: ct);
        var forecast = await forecastService.GetAsync(null, ct);
        if (analytics is null || forecast?.Overload is null)
            return BuildClarification(question, now, fromDate, toDate, days, "Chưa đủ dữ liệu để tổng hợp tình trạng 63 kho.");

        var totalWh = analytics.Warehouses.Count;
        var abnormalCount = analytics.Warehouses.Count(w => w.HealthStatus == "Bất thường");
        var watchCount = analytics.Warehouses.Count(w => w.HealthStatus == "Cần theo dõi");
        var healthyCount = totalWh - abnormalCount - watchCount;
        var totalStock = analytics.Warehouses.Sum(w => w.CurrentStockPackages);
        var totalCap = analytics.Warehouses.Sum(w => w.Capacity);
        var overloadedM2 = forecast.Overload.Warehouses.Count(w => w.IsOverloaded7 || w.IsOverloaded30);
        var topFull = analytics.Warehouses.OrderByDescending(w => w.UtilizationPercent).Take(3).ToList();

        var highlights = new List<string>
        {
            $"Trạng thái sức khỏe: {healthyCount} kho Ổn định, {watchCount} kho Cần theo dõi, {abnormalCount} kho Bất thường.",
            $"Tồn kho toàn hệ thống: {totalStock:N0}/{totalCap:N0} kiện; có {overloadedM2} kho dự kiến quá tải trong 7/30 ngày tới (Module 2).",
            $"Nhu cầu nhận mới toàn hệ thống (Module 1): {forecast.Total7:N0} đơn (7 ngày tới, {forecast.Trend7}) và {forecast.Total30:N0} đơn (30 ngày tới, {forecast.Trend30}).",
            $"Hiệu suất giao nhận ({days} ngày): thành công {analytics.Summary.SuccessRate:N1}%, thất bại {analytics.Summary.FailureRate:N1}%, giao lại {analytics.Summary.RedeliveryRate:N1}%, hoàn {analytics.Summary.ReturnRate:N1}%."
        };
        if (topFull.Count > 0)
            highlights.Add("Top kho lấp đầy cao nhất: " + string.Join(", ", topFull.Select(w => $"{w.WarehouseName} ({w.WarehouseId}: {w.CurrentStockPackages}/{w.Capacity} kiện, {w.UtilizationPercent:N1}%)")) + ".");

        var evidence = new List<AssistantEvidenceDto>
        {
            new("Module 3: OperationsAnalyticsService", "Tổng số kho & phân loại", $"{totalWh} kho ({healthyCount} ổn định / {watchCount} theo dõi / {abnormalCount} bất thường)", windowText),
            new("SQL: KhoHang + TonKho", "Tổng tồn / Sức chứa", $"{totalStock:N0} / {totalCap:N0} kiện", $"Tại {now:dd/MM/yyyy HH:mm}"),
            new("Module 1: DemandForecastService", "Dự báo nhu cầu 7N / 30N", $"{forecast.Total7:N0} đơn / {forecast.Total30:N0} đơn ({forecast.Method})", "30 ngày tới"),
            new("Module 2: DemandForecastService", "Kho dự kiến quá tải 7/30N", $"{overloadedM2} kho ({forecast.Overload.Recommendations.Count} đề xuất điều chuyển)", "7–30 ngày tới"),
            new("Module 3: OperationsAnalyticsService", "Tỷ lệ giao thành công / thất bại", $"{analytics.Summary.SuccessRate:N1}% / {analytics.Summary.FailureRate:N1}% ({analytics.Summary.SucceededCount}/{analytics.Summary.FailedCount} lượt)", windowText)
        };

        return new AssistantAnswerDto(
            question, AssistantIntent.Overview63Warehouses, "Tổng hợp tình trạng 63 kho",
            false, false, now, fromDate, toDate, days,
            $"Hệ thống hiện có {totalWh} kho: {abnormalCount} kho bất thường, {watchCount} kho cần theo dõi, {healthyCount} kho ổn định; {overloadedM2} kho dự kiến quá tải trong 7/30 ngày tới.",
            highlights, evidence,
            [
                new("Xem phân tích 63 kho (Module 3)", "OperationsAnalytics", "Index"),
                new("Xem dự báo & điều chuyển (Module 1 & 2)", "DemandForecast", "Index")
            ],
            [
                "Kho nào đang quá tải và đề xuất điều chuyển đang chờ xử lý?",
                "Giải thích các cảnh báo và bất thường vận hành",
                "Khuyến nghị cải thiện vận hành ưu tiên"
            ]);
    }

    private async Task<AssistantAnswerDto> AnswerWarehouseDetailAsync(
        string question, KhoHang warehouse, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string windowText, CancellationToken ct)
    {
        var forecast = await forecastService.GetAsync(warehouse.MaKhoHang, ct);
        var analytics = await analyticsService.AnalyzeAsync(rangeDays: days, warehouseId: warehouse.MaKhoHang, cancellationToken: ct);
        var whM3 = analytics?.SelectedWarehouse;
        var whM2 = forecast?.Overload?.Warehouses.FirstOrDefault(w => w.WarehouseId == warehouse.MaKhoHang);
        if (whM3 is null || whM2 is null || forecast is null)
            return BuildClarification(question, now, fromDate, toDate, days, $"Không lấy được đầy đủ dữ liệu cho kho {warehouse.MaKhoHang}.");

        var rec = forecast.Overload!.Recommendations.FirstOrDefault(r => r.SourceWarehouseId == warehouse.MaKhoHang);
        var highlights = new List<string>
        {
            $"Tồn kho hiện tại: {whM2.CurrentPackages}/{whM2.Capacity} kiện ({whM3.UtilizationPercent:N1}%), tạm giữ: {whM3.HeldStockPackages} kiện, đang chuyển đến: {whM2.IncomingTransferPackages} kiện.",
            $"Dự báo tồn kho (Module 2): 7 ngày tới {whM2.ProjectedPackages7} kiện ({whM2.Utilization7Percent:N1}%), 30 ngày tới {whM2.ProjectedPackages30} kiện ({whM2.Utilization30Percent:N1}%) — Trạng thái: {whM2.StatusLabel}.",
            $"Hiệu suất giao nhận ({days} ngày): thành công {whM3.SuccessRate:N1}% ({whM3.SucceededJourneys}), thất bại {whM3.FailureRate:N1}% ({whM3.FailedJourneys}), giao lại {whM3.RedeliveryRate:N1}%, hoàn {whM3.ReturnRate:N1}%.",
            $"Chuyển kho & sai lệch: xuất chuyển {whM3.TransfersOut}, nhập chuyển {whM3.TransfersIn}, sai lệch {whM3.DiscrepancyCount} (chờ xử lý: {whM3.PendingDiscrepancyCount})."
        };
        if (rec is not null)
        {
            highlights.Add(!string.IsNullOrEmpty(rec.RecommendedDestinationId)
                ? $"Đề xuất giảm tải: chuyển sang {rec.RecommendedDestinationName} ({rec.RecommendedDestinationId}, còn dư {rec.DestinationSparePackages30} kiện), có {rec.EligibleOrders.Count} đơn đủ điều kiện."
                : "Kho đang quá tải nhưng hiện chưa có kho đích nào đủ sức chứa để đề xuất tự động.");
        }

        var evidence = new List<AssistantEvidenceDto>
        {
            new("SQL: KhoHang + TonKho", $"Tồn / Sức chứa ({warehouse.MaKhoHang})", $"{whM2.CurrentPackages}/{whM2.Capacity} kiện (tạm giữ: {whM3.HeldStockPackages})", $"Tại {now:dd/MM/yyyy HH:mm}"),
            new("Module 1 & 2: DemandForecastService", "Dự báo 7N / 30N", $"Nhập {whM2.InboundOrders7}/{whM2.InboundOrders30} đơn (×{whM2.PackagesPerOrder:N2}) → Tồn dự kiến {whM2.ProjectedPackages7}/{whM2.ProjectedPackages30} kiện", "7–30 ngày tới"),
            new("Module 3: OperationsAnalyticsService", "Giao thành công / thất bại", $"{whM3.SuccessRate:N1}% / {whM3.FailureRate:N1}% (Tổng {whM3.CustomerJourneys} lượt giao khách)", windowText),
            new("SQL: LenhChuyenKho + SaiLechBanGiao", "Chuyển kho & Sai lệch", $"{whM3.TransfersOut} đi / {whM3.TransfersIn} đến · {whM3.PendingDiscrepancyCount} sai lệch chờ xử lý", windowText)
        };

        return new AssistantAnswerDto(
            question, AssistantIntent.WarehouseDetail, $"Chi tiết kho {warehouse.MaKhoHang}",
            false, false, now, fromDate, toDate, days,
            $"Kho {warehouse.TenKho} ({warehouse.MaKhoHang}) hiện lấp đầy {whM3.UtilizationPercent:N1}% ({whM2.CurrentPackages}/{whM2.Capacity} kiện), trạng thái vận hành '{whM3.HealthStatus}', dự báo quá tải '{whM2.StatusLabel}'.",
            highlights, evidence,
            [
                new($"Mở Dự báo & Điều chuyển kho {warehouse.MaKhoHang}", "DemandForecast", "Index", warehouse.MaKhoHang),
                new($"Mở Phân tích hiệu suất kho {warehouse.MaKhoHang}", "OperationsAnalytics", "Index", warehouse.MaKhoHang)
            ],
            [
                "Kho nào đang quá tải và đề xuất điều chuyển đang chờ xử lý?",
                "Giải thích các cảnh báo và bất thường vận hành"
            ]);
    }

    private async Task<AssistantAnswerDto> AnswerPendingTransfersAsync(
        string question, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string windowText, CancellationToken ct)
    {
        var forecast = await forecastService.GetAsync(null, ct);
        var activeTransfersCount = await db.LenhChuyenKhos.AsNoTracking()
            .CountAsync(l => WarehouseTransferState.ActiveStates.Contains(l.TrangThai), ct);
        if (forecast?.Overload is null)
            return BuildClarification(question, now, fromDate, toDate, days, "Chưa có dữ liệu kho để tổng hợp đề xuất điều chuyển.");

        var recs = forecast.Overload.Recommendations;
        var activeShippers = forecast.Overload.ActiveShiftShippers;
        var highlights = new List<string>();
        if (recs.Count == 0)
        {
            highlights.Add("Hiện không có kho nào dự kiến vượt 100% sức chứa cần đề xuất điều chuyển.");
        }
        else
        {
            foreach (var r in recs.Take(6))
            {
                var destText = !string.IsNullOrEmpty(r.RecommendedDestinationId)
                    ? $"→ gợi ý chuyển sang {r.RecommendedDestinationName} ({r.RecommendedDestinationId}, dư {r.DestinationSparePackages30} kiện)"
                    : "→ chưa có kho nhận phù hợp đủ sức chứa";
                highlights.Add($"{r.SourceWarehouseName} ({r.SourceWarehouseId}): tồn {r.SourceCurrentPackages}/{r.SourceCapacity}, dự kiến 7N/30N = {r.SourceProjectedPackages7}/{r.SourceProjectedPackages30} (vượt ~{r.ExcessPackages} kiện), {r.EligibleOrders.Count} đơn đủ điều kiện {destText}.");
            }
        }
        highlights.Add($"Hiện có {activeShippers.Count} Shipper đang trong ca hợp lệ để phân công chuyển kho và {activeTransfersCount} lệnh chuyển kho đang hoạt động.");

        var evidence = new List<AssistantEvidenceDto>
        {
            new("Module 2: DemandForecastService", "Đề xuất điều chuyển đang chờ", $"{recs.Count} kho quá tải cần điều chuyển", "7–30 ngày tới"),
            new("SQL: PhanCongCa + CaLamViec", "Shipper có ca hợp lệ hiện tại", activeShippers.Count > 0 ? $"{activeShippers.Count} Shipper ({string.Join(", ", activeShippers.Select(s => s.ShipperId))})" : "0 Shipper", $"Tại {now:dd/MM/yyyy HH:mm}"),
            new("SQL: LenhChuyenKho", "Lệnh chuyển kho đang hoạt động", $"{activeTransfersCount} lệnh", $"Tại {now:dd/MM/yyyy HH:mm}")
        };

        return new AssistantAnswerDto(
            question, AssistantIntent.PendingTransfers, "Đề xuất điều chuyển đang chờ xử lý",
            false, false, now, fromDate, toDate, days,
            recs.Count > 0
                ? $"Hiện có {recs.Count} đề xuất điều chuyển giảm tải từ Module 2, {activeShippers.Count} Shipper có ca hợp lệ và {activeTransfersCount} lệnh chuyển kho đang hoạt động."
                : $"Không có đề xuất điều chuyển quá tải mới; hiện có {activeTransfersCount} lệnh chuyển kho đang hoạt động.",
            highlights, evidence,
            [
                new("Mở màn hình Phê duyệt điều chuyển (Module 2)", "DemandForecast", "Index"),
                new("Mở Quản lý lệnh chuyển kho", "Admin", "WarehouseTransfers")
            ],
            [
                "Tổng hợp tình trạng 63 kho hiện tại",
                "Giải thích các cảnh báo và bất thường vận hành"
            ]);
    }

    private async Task<AssistantAnswerDto> AnswerAnomaliesAsync(
        string question, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string windowText, CancellationToken ct)
    {
        var analytics = await analyticsService.AnalyzeAsync(rangeDays: days, cancellationToken: ct);
        if (analytics is null)
            return BuildClarification(question, now, fromDate, toDate, days, "Không tải được dữ liệu bất thường vận hành.");

        var high = analytics.Anomalies.Count(a => a.Severity == "Cao");
        var med = analytics.Anomalies.Count - high;
        var highlights = analytics.Anomalies.Count == 0
            ? new List<string> { "Không phát hiện cảnh báo hay bất thường nào trong khoảng thời gian đã chọn." }
            : analytics.Anomalies.Take(8)
                .Select(a => $"[{a.Severity} · {a.Category}] {a.EntityName} ({a.EntityId}) – {a.Title}: {a.MetricEvidence}. {a.Explanation}")
                .ToList();

        var evidence = analytics.Anomalies.Take(6)
            .Select(a => new AssistantEvidenceDto($"Module 3: {a.Category}", $"{a.EntityId} – {a.Title}", a.MetricEvidence, windowText))
            .ToList();
        if (evidence.Count == 0)
            evidence.Add(new("Module 3: OperationsAnalyticsService", "Số cảnh báo bất thường", "0 cảnh báo", windowText));

        return new AssistantAnswerDto(
            question, AssistantIntent.AnomaliesAndAlerts, "Giải thích cảnh báo & bất thường",
            false, false, now, fromDate, toDate, days,
            $"Phát hiện {analytics.Anomalies.Count} cảnh báo/bất thường trong {days} ngày qua ({high} mức Cao, {med} mức Trung bình).",
            highlights, evidence,
            [
                new("Mở Phân tích bất thường (Module 3)", "OperationsAnalytics", "Index"),
                new("Mở Xử lý sai lệch chuyển kho", "Admin", "WarehouseTransfers"),
                new("Mở Kiểm định & Tạm giữ", "Warehouse", "Operations")
            ],
            [
                "Khuyến nghị cải thiện vận hành ưu tiên",
                "Kho nào đang quá tải và đề xuất điều chuyển đang chờ xử lý?"
            ]);
    }

    private async Task<AssistantAnswerDto> AnswerDeliveryPerformanceAsync(
        string question, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string windowText, CancellationToken ct)
    {
        var analytics = await analyticsService.AnalyzeAsync(rangeDays: days, cancellationToken: ct);
        if (analytics is null)
            return BuildClarification(question, now, fromDate, toDate, days, "Chưa có dữ liệu giao nhận trong khoảng thời gian yêu cầu.");

        var s = analytics.Summary;
        var cmp = analytics.Comparison;
        var topFailWh = analytics.Warehouses
            .Where(w => w.SucceededJourneys + w.FailedJourneys >= 5)
            .OrderByDescending(w => w.FailureRate)
            .Take(3)
            .ToList();

        var highlights = new List<string>
        {
            $"Giao thành công: {s.SuccessRate:N1}% ({s.SucceededCount:N0} lượt), biến động so với kỳ trước ({cmp.PreviousFrom:dd/MM}–{cmp.PreviousTo:dd/MM}): {FormatDelta(cmp.SuccessRateDelta)}.",
            $"Giao thất bại: {s.FailureRate:N1}% ({s.FailedCount:N0} lượt), biến động: {FormatDelta(cmp.FailureRateDelta)}.",
            $"Giao lại (LanGiao ≥ 2): {s.RedeliveryRate:N1}% ({s.RedeliveryCount:N0}/{s.TotalCustomerJourneys:N0} lượt), biến động: {FormatDelta(cmp.RedeliveryRateDelta)}.",
            $"Hoàn người gửi: {s.ReturnRate:N1}% ({s.ReturnSucceededCount + s.ReturnFailedCount:N0} lượt, hoàn thành công {s.ReturnSucceededCount}, thất bại {s.ReturnFailedCount}), biến động: {FormatDelta(cmp.ReturnRateDelta)}."
        };
        if (topFailWh.Count > 0)
            highlights.Add("Kho có tỷ lệ thất bại cao nhất (≥ 5 lượt): " + string.Join(", ", topFailWh.Select(w => $"{w.WarehouseName} ({w.FailureRate:N1}%)")) + ".");

        var evidence = new List<AssistantEvidenceDto>
        {
            new("Module 3: HanhTrinhDonHang", "Giao thành công / Thất bại", $"{s.SuccessRate:N1}% ({s.SucceededCount}) / {s.FailureRate:N1}% ({s.FailedCount})", windowText),
            new("Module 3: HanhTrinhDonHang", "Giao lại (LanGiao ≥ 2)", $"{s.RedeliveryRate:N1}% ({s.RedeliveryCount}/{s.TotalCustomerJourneys})", windowText),
            new("Module 3: HanhTrinhDonHang", "Hoàn người gửi", $"{s.ReturnRate:N1}% ({s.ReturnSucceededCount} TC / {s.ReturnFailedCount} TB)", windowText),
            new("Module 3: PeriodComparison", "So sánh kỳ trước", $"Thành công {FormatDelta(cmp.SuccessRateDelta)} · Chênh lệch lượt hoàn tất: {cmp.CompletedJourneysDelta:+#;-#;0}", $"{cmp.PreviousFrom:dd/MM/yyyy} – {cmp.PreviousTo:dd/MM/yyyy}")
        };

        return new AssistantAnswerDto(
            question, AssistantIntent.DeliveryPerformance, "Phân tích hiệu suất giao nhận",
            false, false, now, fromDate, toDate, days,
            $"Trong {days} ngày qua, tỷ lệ giao thành công đạt {s.SuccessRate:N1}% ({FormatDelta(cmp.SuccessRateDelta)} so với kỳ trước), thất bại {s.FailureRate:N1}%, giao lại {s.RedeliveryRate:N1}% và hoàn hàng {s.ReturnRate:N1}%.",
            highlights, evidence,
            [
                new("Mở Phân tích hiệu suất chi tiết (Module 3)", "OperationsAnalytics", "Index"),
                new("Mở Phân công giao hàng", "Admin", "DeliveryAssignments")
            ],
            [
                "Đánh giá năng suất Shipper hiện tại",
                "Phân tích hiệu suất giao nhận 90 ngày qua"
            ]);
    }

    private async Task<AssistantAnswerDto> AnswerShipperProductivityAsync(
        string question, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string windowText, CancellationToken ct)
    {
        var analytics = await analyticsService.AnalyzeAsync(rangeDays: days, cancellationToken: ct);
        if (analytics is null)
            return BuildClarification(question, now, fromDate, toDate, days, "Chưa có dữ liệu năng suất Shipper.");

        var shippers = analytics.Shippers;
        var active = shippers.Where(s => s.TotalJourneys > 0).ToList();
        var topShippers = active.OrderByDescending(s => s.SuccessRate).ThenByDescending(s => s.TotalJourneys).Take(3).ToList();
        var needSupport = shippers.Where(s => s.ProductivityTier == "Cần hỗ trợ").ToList();
        var idle = shippers.Where(s => s.WorkStatus == "Đang làm việc" && s.TotalJourneys == 0).ToList();

        var highlights = new List<string>
        {
            $"Tổng nhân sự Shipper: {shippers.Count} ({active.Count} có phát sinh hành trình trong {days} ngày qua, {idle.Count} đang làm việc nhưng chưa có đơn)."
        };
        if (topShippers.Count > 0)
            highlights.Add("Top năng suất cao: " + string.Join("; ", topShippers.Select(s => $"{s.ShipperName} ({s.ShipperId}): {s.TotalJourneys} lượt, TC {s.SuccessRate:N1}%, TB {s.AvgJourneysPerShift:N1}/ca")) + ".");
        highlights.Add(needSupport.Count > 0
            ? "Shipper cần hỗ trợ: " + string.Join("; ", needSupport.Select(s => $"{s.ShipperName} ({s.ShipperId}): TC {s.SuccessRate:N1}%, TB {s.FailedJourneys} thất bại")) + "."
            : "Không có Shipper nào dưới ngưỡng tỷ lệ giao thành công chuẩn (< 75% với ≥ 5 lượt).");

        var evidence = shippers.Take(6)
            .Select(s => new AssistantEvidenceDto(
                "Module 3: HanhTrinhDonHang + PhanCongCa",
                $"{s.ShipperName} ({s.ShipperId})",
                $"{s.TotalJourneys} lượt · {s.ShiftsWorked} ca · TC {s.SuccessRate:N1}% · {s.ProductivityTier}",
                windowText))
            .ToList();

        return new AssistantAnswerDto(
            question, AssistantIntent.ShipperProductivity, "Phân tích năng suất Shipper",
            false, false, now, fromDate, toDate, days,
            $"Có {active.Count}/{shippers.Count} Shipper phát sinh đơn trong {days} ngày qua; {needSupport.Count} Shipper cần hỗ trợ và {idle.Count} Shipper đang hoạt động chưa phát sinh đơn.",
            highlights, evidence,
            [
                new("Mở Bảng năng suất Shipper (Module 3)", "OperationsAnalytics", "Index"),
                new("Mở Quản lý ca làm việc", "Admin", "Shifts")
            ],
            [
                "Phân tích hiệu suất giao nhận 30 ngày qua",
                "Khuyến nghị cải thiện vận hành ưu tiên"
            ]);
    }

    private async Task<AssistantAnswerDto> AnswerRecommendationsAsync(
        string question, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string windowText, CancellationToken ct)
    {
        var analytics = await analyticsService.AnalyzeAsync(rangeDays: days, cancellationToken: ct);
        var forecast = await forecastService.GetAsync(null, ct);
        if (analytics is null)
            return BuildClarification(question, now, fromDate, toDate, days, "Chưa đủ dữ liệu để đưa ra khuyến nghị.");

        var highlights = analytics.Recommendations
            .Select(r => $"[{r.Priority} · {r.Category}] {r.Action} — Phạm vi: {r.Target}. Lý do: {r.Reason}")
            .ToList();

        var evidence = analytics.Recommendations
            .Select(r => new AssistantEvidenceDto($"Module 3: {r.Category}", r.Target, r.Reason, windowText))
            .ToList();
        if (forecast?.Overload is { } ov)
            evidence.Add(new("Module 2: DemandForecastService", "Đề xuất điều chuyển giảm tải", $"{ov.Recommendations.Count} kho quá tải · {ov.ActiveShiftShippers.Count} Shipper có ca hợp lệ", "7–30 ngày tới"));

        var links = analytics.Recommendations
            .Where(r => !string.IsNullOrEmpty(r.ActionController) && !string.IsNullOrEmpty(r.ActionName))
            .GroupBy(r => (r.ActionController!, r.ActionName!))
            .Select(g => new AssistantActionLinkDto($"Mở {g.First().Category}", g.Key.Item1, g.Key.Item2))
            .ToList();
        if (links.Count == 0)
            links.Add(new("Mở Phân tích hiệu suất (Module 3)", "OperationsAnalytics", "Index"));

        return new AssistantAnswerDto(
            question, AssistantIntent.Recommendations, "Khuyến nghị cải thiện vận hành",
            false, false, now, fromDate, toDate, days,
            $"Tổng hợp {analytics.Recommendations.Count} khuyến nghị vận hành dựa trên dữ liệu thực tế {days} ngày qua và dự báo quá tải 7/30 ngày.",
            highlights, evidence, links,
            [
                "Kho nào đang quá tải và đề xuất điều chuyển đang chờ xử lý?",
                "Giải thích các cảnh báo và bất thường vận hành"
            ]);
    }

    private async Task<(KhoHang? Warehouse, string? ExplicitCodeNotFound)> TryMatchWarehouseAsync(string normalized, CancellationToken ct)
    {
        var warehouses = await db.KhoHangs.AsNoTracking()
            .OrderBy(k => k.MaKhoHang)
            .ToListAsync(ct);

        var codeMatch = ExplicitWarehouseCodePattern.Match(normalized);
        if (codeMatch.Success)
        {
            var code = codeMatch.Value.ToUpperInvariant();
            var exact = warehouses.FirstOrDefault(w => w.MaKhoHang.Equals(code, StringComparison.OrdinalIgnoreCase));
            return exact is not null ? (exact, null) : (null, code);
        }

        // Match by province/warehouse name when user mentions a specific place (e.g. "kho ha noi", "da nang").
        KhoHang? best = null;
        var bestLen = 0;
        foreach (var wh in warehouses)
        {
            var cleanName = NormalizeVietnamese(wh.TenKho)
                .Replace("[simulated]", "")
                .Replace("thanh pho", "")
                .Replace("tinh", "")
                .Trim();
            if (cleanName.Length >= 4 && normalized.Contains(cleanName, StringComparison.Ordinal) && cleanName.Length > bestLen)
            {
                best = wh;
                bestLen = cleanName.Length;
            }
        }
        return (best, null);
    }

    internal static bool IsMutationRequest(string normalized) =>
        ContainsAny(normalized,
            "tao lenh", "tu tao", "phe duyet giup", "duyet giup", "duyet luon", "tu duyet", "tu dong duyet",
            "tu choi giup", "chuyen kho giup", "thuc hien chuyen", "sua du lieu", "cap nhat giup", "xoa don", "khoa tai khoan");

    internal static string ClassifyIntent(string normalized)
    {
        if (ContainsAny(normalized, "dieu chuyen", "chuyen kho", "qua tai", "giam tai", "de xuat chuyen"))
            return AssistantIntent.PendingTransfers;
        if (ContainsAny(normalized, "bat thuong", "canh bao", "sai lech", "su co", "tam giu", "rui ro", "van de"))
            return AssistantIntent.AnomaliesAndAlerts;
        if (ContainsAny(normalized, "shipper", "tai xe", "buu ta", "nang suat", "ca lam", "nhan su giao"))
            return AssistantIntent.ShipperProductivity;
        if (ContainsAny(normalized, "giao thanh cong", "that bai", "giao lai", "hoan hang", "hoan nguoi gui", "ty le giao", "hieu suat giao"))
            return AssistantIntent.DeliveryPerformance;
        if (ContainsAny(normalized, "khuyen nghi", "cai thien", "nen lam gi", "giai phap", "toi uu", "hanh dong"))
            return AssistantIntent.Recommendations;
        if (ContainsAny(normalized, "tong quan", "tong hop", "tinh trang", "tinh hinh", "63 kho", "tat ca kho", "toan he thong", "suc chua", "du bao", "bao cao"))
            return AssistantIntent.Overview63Warehouses;
        return AssistantIntent.ClarificationNeeded;
    }

    internal static int? ExtractRangeDays(string normalized)
    {
        if (ContainsAny(normalized, "7 ngay", "1 tuan", "tuan qua")) return 7;
        if (ContainsAny(normalized, "90 ngay", "3 thang", "quy qua")) return 90;
        if (ContainsAny(normalized, "365 ngay", "1 nam", "ca nam")) return 365;
        if (ContainsAny(normalized, "30 ngay", "1 thang", "thang qua")) return 30;
        return null;
    }

    internal static string NormalizeVietnamese(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var replaced = text.Replace('đ', 'd').Replace('Đ', 'D').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(replaced.Length);
        foreach (var c in replaced)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.ToLowerInvariant(c));
        }
        return Regex.Replace(sb.ToString().Normalize(NormalizationForm.FormC), @"\s+", " ").Trim();
    }

    private static bool ContainsAny(string text, params string[] terms) =>
        terms.Any(term => text.Contains(term, StringComparison.Ordinal));

    private static string FormatDelta(decimal delta) => delta > 0 ? $"+{delta:N1}%" : $"{delta:N1}%";

    private static AssistantAnswerDto BuildClarification(
        string question, DateTime now, DateOnly fromDate, DateOnly toDate, int days, string message) =>
        new(
            question,
            AssistantIntent.ClarificationNeeded,
            "Cần làm rõ câu hỏi",
            IsClarification: true,
            IsMutationRefused: false,
            now,
            fromDate,
            toDate,
            days,
            message,
            [
                "Trợ lý chỉ trả lời dựa trên dữ liệu thực tế trong SQL Server và không suy đoán khi thiếu ngữ cảnh.",
                "Bạn có thể hỏi theo mã kho (ví dụ: DMOK01), tên tỉnh/thành (ví dụ: Hà Nội, Đà Nẵng) hoặc chọn nhanh một câu hỏi gợi ý."
            ],
            [],
            [
                new("Mở Phân tích hiệu suất (Module 3)", "OperationsAnalytics", "Index"),
                new("Mở Dự báo & Điều chuyển (Module 1 & 2)", "DemandForecast", "Index")
            ],
            DefaultSuggestedQuestions.Take(4).ToList());
}
