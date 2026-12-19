// ============================================================================
// ShipperAssistantService.cs — Trợ lý AI chỉ đọc cho Shipper: khóa chặt theo MaNhanVien, không bịa số liệu, có Evidence.
// ============================================================================

using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed partial class ShipperAssistantService(
    ApplicationDbContext db,
    ShipperRouteAdvisorService routeAdvisor,
    ShipperInsightsService insightsService,
    TimeProvider clock)
{
    public static readonly IReadOnlyList<string> DefaultSuggestedQuestions =
    [
        "Tôi còn bao nhiêu đơn chưa giao?",
        "Nên giao đơn nào trước?",
        "Tôi đang giữ bao nhiêu tiền COD?",
        "Ca hôm nay mấy giờ hết?",
        "Có lệnh chuyển kho nào chờ tôi nhận không?",
        "Hiệu suất giao hàng của tôi thế nào?"
    ];

    private static readonly string[] MutationKeywords =
    [
        "cap nhat giao thanh cong", "xac nhan giao", "huy don", "xoa don",
        "nop cod giup", "bat dau dot giao giup", "chot ca giup", "check in giup",
        "check out giup", "tu choi nhan giup", "sua trang thai", "doi trang thai"
    ];

    public async Task<ShipperAssistantAnswerDto> AskAsync(
        string shipperId,
        string shipperName,
        string? rawQuestion,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetLocalNow().DateTime;
        var ts = now.ToString("HH:mm dd/MM/yyyy");
        var question = rawQuestion?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(question))
        {
            return new ShipperAssistantAnswerDto(
                ShipperAssistantIntent.Unknown,
                "Cần câu hỏi cụ thể",
                "Bạn hãy nhập câu hỏi về đơn đang giao, thứ tự giao hàng, tiền COD đang giữ, lịch ca hoặc lệnh chuyển kho của bạn.",
                Array.Empty<string>(),
                Array.Empty<ShipperEvidenceItem>(),
                [new ShipperActionLink("Xem Đơn đang giao", "Shipper", "MyDeliveries")],
                DefaultSuggestedQuestions,
                now,
                IsClarification: true);
        }

        var normalized = ShipperRouteAdvisorService.NormalizeKey(question);

        if (IsMutationRequest(normalized))
        {
            return new ShipperAssistantAnswerDto(
                ShipperAssistantIntent.MutationRefused,
                "Từ chối thao tác ghi",
                "Trợ lý AI chỉ hỗ trợ tra cứu và tư vấn từ dữ liệu thực tế, không thể tự cập nhật trạng thái đơn, nộp COD hay chốt ca thay Shipper.",
                ["Vui lòng thực hiện trực tiếp tại các màn hình nghiệp vụ tương ứng để đảm bảo ghi nhận chữ ký, ảnh minh chứng và nhật ký hệ thống."],
                [new ShipperEvidenceItem("Quy tắc bảo mật", "Chế độ hoạt động", "Chỉ đọc (Read-only)", ts)],
                [
                    new ShipperActionLink("Đơn đang giao", "Shipper", "MyDeliveries"),
                    new ShipperActionLink("Điểm danh & bàn giao", "Shipper", "Operations"),
                    new ShipperActionLink("Lịch ca & COD", "Shipper", "WorkSchedule")
                ],
                DefaultSuggestedQuestions,
                now,
                IsMutationRefused: true);
        }

        var orderMatch = OrderIdRegex().Match(question.ToUpperInvariant());
        if (orderMatch.Success)
        {
            return await HandleOrderLookupAsync(shipperId, orderMatch.Groups[1].Value, now, ts, cancellationToken);
        }

        var intent = DetectIntent(normalized);
        return intent switch
        {
            ShipperAssistantIntent.RoutePriority => await HandleRoutePriorityAsync(shipperId, now, ts, cancellationToken),
            ShipperAssistantIntent.CodHeld => await HandleCodHeldAsync(shipperId, now, ts, cancellationToken),
            ShipperAssistantIntent.ShiftSchedule => await HandleShiftScheduleAsync(shipperId, now, ts, cancellationToken),
            ShipperAssistantIntent.InterWarehouseTransfers => await HandleTransfersAsync(shipperId, now, ts, cancellationToken),
            ShipperAssistantIntent.PersonalPerformance => await HandlePerformanceAsync(shipperId, shipperName, now, ts, cancellationToken),
            ShipperAssistantIntent.ActiveDeliveries => await HandleActiveDeliveriesAsync(shipperId, now, ts, cancellationToken),
            _ => new ShipperAssistantAnswerDto(
                ShipperAssistantIntent.Unknown,
                "Chưa rõ ý định câu hỏi",
                "Tôi chưa nhận diện rõ bạn muốn tra cứu nội dung nào. Bạn có thể chọn một trong các câu hỏi gợi ý bên dưới hoặc nhập kèm mã vận đơn (ví dụ: DH...).",
                Array.Empty<string>(),
                Array.Empty<ShipperEvidenceItem>(),
                [
                    new ShipperActionLink("Đơn đang giao", "Shipper", "MyDeliveries"),
                    new ShipperActionLink("Thống kê cá nhân", "Shipper", "Insights")
                ],
                DefaultSuggestedQuestions,
                now,
                IsClarification: true)
        };
    }

    internal static ShipperAssistantIntent DetectIntent(string normalized)
    {
        if (ContainsAny(normalized, "cod", "thu ho", "tien mat", "tien dang giu", "nop tien", "doi soat"))
            return ShipperAssistantIntent.CodHeld;

        if (ContainsAny(normalized, "chuyen kho", "lien kho", "lenh chuyen"))
            return ShipperAssistantIntent.InterWarehouseTransfers;

        if (ContainsAny(normalized, "ca hom nay", "lich ca", "het ca", "gio lam", "ca lam", "diem danh", "check in", "check out"))
            return ShipperAssistantIntent.ShiftSchedule;

        if (ContainsAny(normalized, "giao don nao truoc", "thu tu", "lo trinh", "cum", "uu tien", "kho giao", "rui ro", "nen giao"))
            return ShipperAssistantIntent.RoutePriority;

        if (ContainsAny(normalized, "hieu suat", "nang suat", "ty le", "thanh cong", "thong ke", "tuan nay", "thang nay"))
            return ShipperAssistantIntent.PersonalPerformance;

        if (ContainsAny(normalized, "bao nhieu don", "con don", "don chua giao", "don dang giao", "cho lay", "nhiem vu"))
            return ShipperAssistantIntent.ActiveDeliveries;

        return ShipperAssistantIntent.Unknown;
    }

    private async Task<ShipperAssistantAnswerDto> HandleActiveDeliveriesAsync(
        string shipperId, DateTime now, string ts, CancellationToken ct)
    {
        var active = await db.HanhTrinhDonHangs.AsNoTracking()
            .Where(h => h.MaNhanVien == shipperId && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai))
            .ToListAsync(ct);

        var waiting = active.Count(h => DeliveryJourneyState.IsWaitingForPickup(h.TrangThai));
        var received = active.Count(h => h.TrangThai == DeliveryJourneyState.Received);
        var delivering = active.Count(h => h.TrangThai == "Đang giao");
        var waitingExport = active.Count(h => h.TrangThai == DeliveryJourneyState.WaitingForExport);

        var summary = active.Count == 0
            ? "Hiện tại bạn không có đơn giao khách nào đang hoạt động."
            : $"Bạn đang có tổng cộng {active.Count} đơn hoạt động: {delivering} đơn đang giao, {received} đơn đã quét nhận chờ xuất phát, {waiting} đơn chờ lấy hàng"
              + (waitingExport > 0 ? $" và {waitingExport} đơn chờ Admin xác nhận xuất kho." : ".");

        var highlights = new List<string>();
        if (delivering > 0) highlights.Add($"Đang giao ngoài tuyến: {delivering} đơn.");
        if (received > 0) highlights.Add($"Đã nhận hàng tại kho, chờ bấm Bắt đầu đợt giao: {received} đơn.");
        if (waiting > 0) highlights.Add($"Chờ quét nhận tại kho: {waiting} đơn.");

        return new ShipperAssistantAnswerDto(
            ShipperAssistantIntent.ActiveDeliveries,
            "Tổng hợp đơn đang phụ trách",
            summary,
            highlights,
            [
                new ShipperEvidenceItem("HanhTrinhDonHang", "Tổng đơn hoạt động", $"{active.Count} đơn", ts),
                new ShipperEvidenceItem("HanhTrinhDonHang", "Đang giao", $"{delivering} đơn", ts),
                new ShipperEvidenceItem("HanhTrinhDonHang", "Đã nhận / Chờ lấy", $"{received} / {waiting} đơn", ts)
            ],
            [new ShipperActionLink("Mở Đơn đang giao", "Shipper", "MyDeliveries")],
            ["Nên giao đơn nào trước?", "Tôi đang giữ bao nhiêu tiền COD?", "Ca hôm nay mấy giờ hết?"],
            now);
    }

    private async Task<ShipperAssistantAnswerDto> HandleRoutePriorityAsync(
        string shipperId, DateTime now, string ts, CancellationToken ct)
    {
        var active = await db.HanhTrinhDonHangs.AsNoTracking()
            .Include(h => h.DonHang)
            .Where(h => h.MaNhanVien == shipperId && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai))
            .ToListAsync(ct);

        var plan = await routeAdvisor.BuildPlanAsync(active, ct);
        if (plan.TotalActiveStops == 0)
        {
            return new ShipperAssistantAnswerDto(
                ShipperAssistantIntent.RoutePriority,
                "Gợi ý thứ tự giao hàng",
                "Hiện chưa có đơn hoạt động nào để sắp xếp lộ trình.",
                Array.Empty<string>(),
                [new ShipperEvidenceItem("ShipperRouteAdvisor", "Số điểm giao", "0 điểm", ts)],
                [new ShipperActionLink("Xem Đơn đang giao", "Shipper", "MyDeliveries")],
                ["Ca hôm nay mấy giờ hết?", "Có lệnh chuyển kho nào chờ tôi nhận không?"],
                now);
        }

        var topStops = plan.OrderedStops.Take(5).Select(s =>
            $"#{s.StopOrder} {s.OrderId} ({s.ClusterLabel}) — {s.PriorityLabel} · Rủi ro {s.RiskLevel}" +
            (s.PriorityReasons.Count > 0 ? $" [{string.Join(", ", s.PriorityReasons)}]" : string.Empty)).ToList();

        return new ShipperAssistantAnswerDto(
            ShipperAssistantIntent.RoutePriority,
            "Gợi ý thứ tự giao hàng & cảnh báo rủi ro",
            plan.SummaryNote,
            topStops,
            [
                new ShipperEvidenceItem("ShipperRouteAdvisor", "Tổng điểm / Cụm", $"{plan.TotalActiveStops} điểm / {plan.ClusterCount} cụm", ts),
                new ShipperEvidenceItem("ShipperRouteAdvisor", "Ưu tiên cao / Rủi ro cao", $"{plan.UrgentStopCount} / {plan.HighRiskCount} đơn", ts),
                new ShipperEvidenceItem("ShipperRouteAdvisor", "Điểm dừng #1", $"{plan.OrderedStops[0].OrderId} ({plan.OrderedStops[0].ClusterLabel})", ts)
            ],
            [new ShipperActionLink("Xem lộ trình trên Đơn đang giao", "Shipper", "MyDeliveries")],
            ["Tôi đang giữ bao nhiêu tiền COD?", "Ca hôm nay mấy giờ hết?"],
            now);
    }

    private async Task<ShipperAssistantAnswerDto> HandleCodHeldAsync(
        string shipperId, DateTime now, string ts, CancellationToken ct)
    {
        var held = await new CodLedgerService(db).HeldAsync(shipperId);
        var codCount = await db.ThanhToans.AsNoTracking()
            .CountAsync(t => t.MaShipper == shipperId
                && (t.PhuongThucThanhToan == "COD" || t.PhuongThucThanhToan == "Tiền mặt (COD)")
                && (t.CodCollected ?? 0m) > 0m, ct);

        var summary = held > 0
            ? $"Bạn hiện đang giữ {held:N0} đ tiền COD chưa bàn giao về kho."
            : "Bạn hiện không còn giữ tiền COD chưa bàn giao (0 đ).";

        var highlights = new List<string>
        {
            held > 0
                ? "Cần bàn giao đầy đủ tiền COD đang giữ tại màn hình Lịch ca & COD trước khi chốt ca."
                : "Trạng thái COD sạch, không ảnh hưởng điều kiện chốt ca."
        };

        return new ShipperAssistantAnswerDto(
            ShipperAssistantIntent.CodHeld,
            "Tra cứu tiền COD đang giữ",
            summary,
            highlights,
            [
                new ShipperEvidenceItem("CodLedgerService", "COD đang giữ chưa nộp", $"{held:N0} đ", ts),
                new ShipperEvidenceItem("ThanhToan", "Tổng chứng từ COD đã thu", $"{codCount} giao dịch", ts)
            ],
            [
                new ShipperActionLink("Xem Lịch ca & COD", "Shipper", "WorkSchedule"),
                new ShipperActionLink("Điểm danh & bàn giao", "Shipper", "Operations")
            ],
            ["Ca hôm nay mấy giờ hết?", "Tôi còn bao nhiêu đơn chưa giao?"],
            now);
    }

    private async Task<ShipperAssistantAnswerDto> HandleShiftScheduleAsync(
        string shipperId, DateTime now, string ts, CancellationToken ct)
    {
        var today = now.Date;
        var shifts = await db.PhanCongCas.AsNoTracking()
            .Include(p => p.CaLamViec)
            .Where(p => p.MaNhanVien == shipperId
                && p.NgayLam >= today.AddDays(-1)
                && p.NgayLam <= today.AddDays(3)
                && p.TrangThai != "Đã hủy")
            .OrderBy(p => p.NgayLam)
            .ToListAsync(ct);

        if (shifts.Count == 0)
        {
            return new ShipperAssistantAnswerDto(
                ShipperAssistantIntent.ShiftSchedule,
                "Lịch ca làm việc",
                "Bạn không có ca làm việc nào được phân công hôm nay hoặc trong 3 ngày tới.",
                Array.Empty<string>(),
                [new ShipperEvidenceItem("PhanCongCa", "Số ca sắp tới", "0 ca", ts)],
                [new ShipperActionLink("Xem Lịch ca & COD", "Shipper", "WorkSchedule")],
                ["Tôi còn bao nhiêu đơn chưa giao?", "Hiệu suất giao hàng của tôi thế nào?"],
                now);
        }

        var todayShifts = shifts.Where(s => s.NgayLam.Date == today).ToList();
        var summary = todayShifts.Count > 0
            ? $"Hôm nay ({today:dd/MM/yyyy}) bạn có {todayShifts.Count} ca làm việc."
            : $"Hôm nay bạn không có ca; ca gần nhất vào ngày {shifts[0].NgayLam:dd/MM/yyyy}.";

        var highlights = shifts.Take(4).Select(s =>
        {
            var start = s.CaLamViec?.GioBatDau.ToString("HH:mm") ?? "--:--";
            var end = s.CaLamViec?.GioKetThuc.ToString("HH:mm") ?? "--:--";
            var checkedIn = s.GioVaoThucTe.HasValue ? $"Đã check-in lúc {s.GioVaoThucTe.Value:HH:mm}" : "Chưa check-in";
            return $"Ngày {s.NgayLam:dd/MM/yyyy}: {s.CaLamViec?.TenCa ?? s.MaCa} ({start}–{end}) · {s.TrangThai} · {checkedIn}";
        }).ToList();

        return new ShipperAssistantAnswerDto(
            ShipperAssistantIntent.ShiftSchedule,
            "Lịch ca làm việc",
            summary,
            highlights,
            [
                new ShipperEvidenceItem("PhanCongCa", "Ca hôm nay", $"{todayShifts.Count} ca", ts),
                new ShipperEvidenceItem("PhanCongCa", "Tổng ca (hôm qua → +3 ngày)", $"{shifts.Count} ca", ts)
            ],
            [
                new ShipperActionLink("Điểm danh ca", "Shipper", "Operations"),
                new ShipperActionLink("Xem Lịch ca & COD", "Shipper", "WorkSchedule")
            ],
            ["Tôi còn bao nhiêu đơn chưa giao?", "Tôi đang giữ bao nhiêu tiền COD?"],
            now);
    }

    private async Task<ShipperAssistantAnswerDto> HandleTransfersAsync(
        string shipperId, DateTime now, string ts, CancellationToken ct)
    {
        var transfers = await db.LenhChuyenKhos.AsNoTracking()
            .Include(l => l.KhoNguon)
            .Include(l => l.KhoDich)
            .Where(l => l.MaShipperLienKho == shipperId
                && WarehouseTransferState.ActiveStates.Contains(l.TrangThai))
            .OrderByDescending(l => l.ThoiGianTao)
            .ToListAsync(ct);

        var summary = transfers.Count == 0
            ? "Hiện không có lệnh chuyển kho liên tỉnh nào đang chờ bạn xử lý."
            : $"Bạn đang có {transfers.Count} lệnh chuyển kho hoạt động.";

        var highlights = transfers.Take(5).Select(t =>
            $"{t.MaLenhChuyen} (Đơn {t.MaDonHang}): {t.KhoNguon?.TenKho ?? t.MaKhoNguon} → {t.KhoDich?.TenKho ?? t.MaKhoDich} · Trạng thái: {t.TrangThai}").ToList();

        return new ShipperAssistantAnswerDto(
            ShipperAssistantIntent.InterWarehouseTransfers,
            "Lệnh chuyển kho liên kho",
            summary,
            highlights,
            [new ShipperEvidenceItem("LenhChuyenKho", "Lệnh đang hoạt động", $"{transfers.Count} lệnh", ts)],
            [new ShipperActionLink("Mở Lệnh chuyển kho", "InterWarehouse", "Index")],
            ["Tôi còn bao nhiêu đơn chưa giao?", "Ca hôm nay mấy giờ hết?"],
            now);
    }

    private async Task<ShipperAssistantAnswerDto> HandlePerformanceAsync(
        string shipperId, string shipperName, DateTime now, string ts, CancellationToken ct)
    {
        var stats = await insightsService.GetInsightsAsync(shipperId, shipperName, ct);
        var summary = stats.Last30DaysTotal == 0
            ? "Bạn chưa có hành trình giao hàng hoàn tất nào trong 30 ngày gần nhất."
            : $"Trong 30 ngày qua, bạn hoàn thành {stats.Last30DaysDelivered}/{stats.Last30DaysTotal} đơn (tỷ lệ thành công {stats.Last30DaysSuccessRate:N1}%), trung bình {stats.AvgDeliveredPerShift:N1} đơn/ca.";

        var highlights = new List<string>
        {
            $"7 ngày gần nhất: {stats.Last7DaysDelivered}/{stats.Last7DaysTotal} đơn thành công ({stats.Last7DaysSuccessRate:N1}%).",
            $"30 ngày gần nhất: {stats.Last30DaysDelivered} thành công, {stats.Last30DaysFailed} thất bại trên {stats.Last30DaysShiftsWorked} ca làm việc."
        };
        if (stats.AvgDeliveryMinutes.HasValue)
            highlights.Add($"Thời gian giao trung bình mỗi đơn: {stats.AvgDeliveryMinutes.Value:N1} phút.");
        if (stats.ImprovementTips.Count > 0)
            highlights.Add($"Gợi ý: {stats.ImprovementTips[0]}");

        return new ShipperAssistantAnswerDto(
            ShipperAssistantIntent.PersonalPerformance,
            "Hiệu suất giao hàng cá nhân",
            summary,
            highlights,
            [
                new ShipperEvidenceItem("HanhTrinhDonHang (7 ngày)", "Tỷ lệ thành công", $"{stats.Last7DaysSuccessRate:N1}% ({stats.Last7DaysDelivered}/{stats.Last7DaysTotal})", ts),
                new ShipperEvidenceItem("HanhTrinhDonHang (30 ngày)", "Tỷ lệ thành công", $"{stats.Last30DaysSuccessRate:N1}% ({stats.Last30DaysDelivered}/{stats.Last30DaysTotal})", ts),
                new ShipperEvidenceItem("PhanCongCa (30 ngày)", "Đơn thành công / ca", $"{stats.AvgDeliveredPerShift:N1} đơn/ca", ts)
            ],
            [new ShipperActionLink("Xem chi tiết Thống kê cá nhân", "Shipper", "Insights")],
            ["Nên giao đơn nào trước?", "Tôi đang giữ bao nhiêu tiền COD?"],
            now);
    }

    private async Task<ShipperAssistantAnswerDto> HandleOrderLookupAsync(
        string shipperId, string orderId, DateTime now, string ts, CancellationToken ct)
    {
        var journey = await db.HanhTrinhDonHangs.AsNoTracking()
            .Include(h => h.DonHang)
            .Where(h => h.MaNhanVien == shipperId && h.MaDonHang == orderId)
            .OrderByDescending(h => h.ThoiGianTiepNhan)
            .FirstOrDefaultAsync(ct);

        if (journey == null)
        {
            return new ShipperAssistantAnswerDto(
                ShipperAssistantIntent.OrderLookup,
                $"Tra cứu đơn {orderId}",
                $"Không tìm thấy đơn {orderId} trong danh sách hành trình được phân công cho bạn (trợ lý chỉ tra cứu đơn thuộc quyền phụ trách của bạn).",
                Array.Empty<string>(),
                [new ShipperEvidenceItem("HanhTrinhDonHang", $"Đơn {orderId}", "Không thuộc phạm vi Shipper", ts)],
                [new ShipperActionLink("Xem Đơn đang giao", "Shipper", "MyDeliveries")],
                ["Tôi còn bao nhiêu đơn chưa giao?", "Nên giao đơn nào trước?"],
                now,
                IsClarification: true);
        }

        var isReturn = DeliveryTaskKind.IsReturn(journey);
        var recipient = isReturn ? journey.DonHang?.TenNguoiNhanHoan : journey.DonHang?.TenNguoiNhan;
        var address = isReturn ? journey.DonHang?.DiaChiHoanNguoiGui : journey.DonHang?.DiaChiNguoiNhan;
        var cod = journey.DonHang?.SoTienCOD ?? 0m;

        var summary = $"Đơn {orderId} ({DeliveryTaskKind.Label(journey)}) hiện ở trạng thái \"{journey.TrangThai}\".";
        var highlights = new List<string>
        {
            $"Người nhận: {recipient ?? "Chưa rõ"} · Địa chỉ: {address ?? "Chưa rõ"}",
            $"Thu hộ COD: {cod:N0} đ · Số lần giao trước đó: {journey.DonHang?.SoLanGiaoKhach ?? 0}"
        };

        return new ShipperAssistantAnswerDto(
            ShipperAssistantIntent.OrderLookup,
            $"Tra cứu đơn {orderId}",
            summary,
            highlights,
            [
                new ShipperEvidenceItem("HanhTrinhDonHang", "Trạng thái hành trình", journey.TrangThai, ts),
                new ShipperEvidenceItem("DonHang", "COD dự kiến", $"{cod:N0} đ", ts)
            ],
            [new ShipperActionLink("Mở Đơn đang giao", "Shipper", "MyDeliveries")],
            ["Nên giao đơn nào trước?", "Tôi đang giữ bao nhiêu tiền COD?"],
            now);
    }

    private static bool IsMutationRequest(string normalized) =>
        MutationKeywords.Any(k => normalized.Contains(k, StringComparison.Ordinal));

    private static bool ContainsAny(string haystack, params string[] needles) =>
        needles.Any(n => haystack.Contains(n, StringComparison.Ordinal));

    [GeneratedRegex(@"\b(DH[A-Z0-9_-]{3,20})\b", RegexOptions.CultureInvariant)]
    private static partial Regex OrderIdRegex();
}
