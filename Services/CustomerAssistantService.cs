// ============================================================================
// CustomerAssistantService.cs — Bộ xử lý câu hỏi tự nhiên cho Trợ lý AI Khách hàng
// (tra cứu đơn, phí, COD, hướng dẫn tạo đơn và phản hồi dữ liệu thực từ CSDL).
// ============================================================================

using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public static class CustomerAssistantIntent
{
    public const string OrderDetail = "OrderDetail";
    public const string ActiveOrders = "ActiveOrders";
    public const string FeeAndHoldStatus = "FeeAndHoldStatus";
    public const string CodSummary = "CodSummary";
    public const string DeliverySummary = "DeliverySummary";
    public const string MutationRefused = "MutationRefused";
    public const string ClarificationNeeded = "ClarificationNeeded";
}

// Strictly read-only, customer-scoped tracking assistant (never reveals other customers' orders).
public sealed class CustomerAssistantService(ApplicationDbContext db, TimeProvider clock)
{
    private static readonly Regex OrderCodePattern =
        new(@"\b(?:dmodh|dh)[a-z0-9_-]{2,16}\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static IReadOnlyList<string> DefaultSuggestedQuestions { get; } =
    [
        "Đơn hàng gần nhất của tôi đang ở đâu?",
        "Các đơn hàng đang vận chuyển của tôi",
        "Có đơn nào đang chờ xác nhận phí hoặc tạm giữ không?",
        "Tổng tiền COD các đơn của tôi hiện tại là bao nhiêu?",
        "Thống kê tỷ lệ giao thành công và hoàn hàng của tôi"
    ];

    public async Task<CustomerAssistantAnswerDto> AskAsync(
        string customerId,
        string? question,
        CancellationToken cancellationToken = default)
    {
        var now = clock.GetLocalNow().DateTime;
        var rawQuestion = (question ?? string.Empty).Trim();
        var normalized = OperationsAssistantService.NormalizeVietnamese(rawQuestion);

        if (string.IsNullOrWhiteSpace(rawQuestion))
        {
            return BuildClarification(rawQuestion, now,
                "Vui lòng nhập mã đơn hàng (ví dụ: DMODH0001) hoặc câu hỏi về tiến độ giao hàng, phí cần xác nhận, hay tiền COD của bạn.");
        }

        // 1. Refuse any request to mutate orders/fees/addresses on customer's behalf.
        if (IsMutationRequest(normalized))
        {
            return new CustomerAssistantAnswerDto(
                rawQuestion,
                CustomerAssistantIntent.MutationRefused,
                "Không hỗ trợ tự thao tác đơn hàng",
                IsClarification: false,
                IsMutationRefused: true,
                now,
                "Trợ lý tra cứu chỉ có quyền đọc thông tin đơn hàng của bạn; hệ thống không tự hủy đơn, không tự xác nhận phí và không tự đổi địa chỉ giao hàng.",
                [
                    "Để xác nhận hoặc từ chối phí chính thức, vui lòng thao tác trực tiếp tại mục Xác nhận phí.",
                    "Để tạo đơn mới hoặc theo dõi chi tiết, vui lòng sử dụng mục Đơn hàng của tôi."
                ],
                [
                    new("Chính sách bảo mật", "Chế độ trợ lý", "Read-only theo đúng tài khoản khách hàng", now.ToString("dd/MM/yyyy HH:mm"))
                ],
                [
                    new("Mở Đơn hàng của tôi", "Customer", "Orders"),
                    new("Mở Xác nhận phí", "Customer", "Fees"),
                    new("Mở COD của tôi", "Cod", "Index")
                ],
                DefaultSuggestedQuestions.Take(3).ToList());
        }

        // 2. Explicit order code lookup (strictly scoped to customerId to prevent IDOR/leakage).
        var codeMatch = OrderCodePattern.Match(normalized);
        if (codeMatch.Success)
        {
            var requestedCode = codeMatch.Value.ToUpperInvariant();
            return await AnswerOrderByCodeAsync(rawQuestion, customerId, requestedCode, now, cancellationToken);
        }

        // 3. Latest order lookup.
        if (ContainsAny(normalized, "gan nhat", "moi nhat", "vua tao", "moi tao", "don cuoi"))
        {
            var latestCode = await db.DonHangs.AsNoTracking()
                .Where(d => d.MaKhachHang == customerId)
                .OrderByDescending(d => d.ThoiGianTao)
                .Select(d => d.MaDonHang)
                .FirstOrDefaultAsync(cancellationToken);
            if (latestCode is null)
                return BuildClarification(rawQuestion, now, "Bạn chưa có đơn hàng nào trong hệ thống.");
            return await AnswerOrderByCodeAsync(rawQuestion, customerId, latestCode, now, cancellationToken);
        }

        // 4. Route customer operational intents.
        var intent = ClassifyIntent(normalized);
        return intent switch
        {
            CustomerAssistantIntent.FeeAndHoldStatus => await AnswerFeeAndHoldAsync(rawQuestion, customerId, now, cancellationToken),
            CustomerAssistantIntent.CodSummary => await AnswerCodSummaryAsync(rawQuestion, customerId, now, cancellationToken),
            CustomerAssistantIntent.ActiveOrders => await AnswerActiveOrdersAsync(rawQuestion, customerId, now, cancellationToken),
            CustomerAssistantIntent.DeliverySummary => await AnswerDeliverySummaryAsync(rawQuestion, customerId, now, cancellationToken),
            _ => BuildClarification(rawQuestion, now,
                "Chưa nhận diện được mã đơn hàng hoặc nội dung bạn muốn tra cứu. Vui lòng nhập mã đơn (ví dụ: DMODH0001) hoặc chọn nhanh một câu hỏi gợi ý bên dưới.")
        };
    }

    private async Task<CustomerAssistantAnswerDto> AnswerOrderByCodeAsync(
        string question, string customerId, string orderCode, DateTime now, CancellationToken ct)
    {
        var order = await db.DonHangs.AsNoTracking()
            .FirstOrDefaultAsync(d => d.MaKhachHang == customerId && d.MaDonHang == orderCode, ct);

        // Do not reveal whether the order belongs to another customer.
        if (order is null)
        {
            return BuildClarification(question, now,
                $"Không tìm thấy mã đơn hàng '{orderCode}' trong danh sách đơn hàng của bạn. Vui lòng kiểm tra lại mã đơn tại mục Đơn hàng của tôi.");
        }

        var stock = await db.TonKhos.AsNoTracking()
            .Include(t => t.KhoHang)
            .FirstOrDefaultAsync(t => t.MaDonHang == order.MaDonHang && (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock), ct);
        var latestJourney = await db.HanhTrinhDonHangs.AsNoTracking()
            .Where(h => h.MaDonHang == order.MaDonHang)
            .OrderByDescending(h => h.ThoiGianTiepNhan)
            .FirstOrDefaultAsync(ct);
        var latestTransfer = await db.LenhChuyenKhos.AsNoTracking()
            .Include(l => l.KhoNguon)
            .Include(l => l.KhoDich)
            .Where(l => l.MaDonHang == order.MaDonHang)
            .OrderByDescending(l => l.ThoiGianTao)
            .FirstOrDefaultAsync(ct);
        var payment = await db.ThanhToans.AsNoTracking()
            .Where(t => t.MaDonHang == order.MaDonHang)
            .OrderByDescending(t => t.MaThanhToan)
            .FirstOrDefaultAsync(ct);

        var explanation = ExplainOrderStatus(order.TrangThaiDonHang);
        var highlights = new List<string>
        {
            $"Trạng thái hiện tại: {order.TrangThaiDonHang} — {explanation}",
            $"Người nhận: {order.TenNguoiNhan} · Địa chỉ: {order.DiaChiNguoiNhan ?? "Chưa cập nhật"} · Số lần giao khách: {order.SoLanGiaoKhach}."
        };

        if (stock is not null)
            highlights.Add($"Vị trí kho hiện tại: {stock.KhoHang?.TenKho ?? stock.MaKhoHang} ({stock.SoLuongKienHang} kiện, trạng thái kho: {stock.TrangThai}).");
        if (latestTransfer is not null)
            highlights.Add($"Chuyển kho liên tỉnh gần nhất ({latestTransfer.MaLenhChuyen}): {latestTransfer.KhoNguon?.TenKho ?? latestTransfer.MaKhoNguon} → {latestTransfer.KhoDich?.TenKho ?? latestTransfer.MaKhoDich} ({latestTransfer.TrangThai}).");
        if (latestJourney is not null)
            highlights.Add($"Hành trình gần nhất ({latestJourney.LoaiNhiemVu}, lần {latestJourney.LanGiao ?? 1}): {latestJourney.TrangThai} lúc {latestJourney.ThoiGianTiepNhan:dd/MM/yyyy HH:mm}.");
        if (!string.IsNullOrWhiteSpace(order.TrangThaiXacNhanPhi) && order.TrangThaiXacNhanPhi != "Không cần xác nhận")
            highlights.Add($"Trạng thái phí: {order.TrangThaiXacNhanPhi} (Tạm tính: {order.PhiTamTinh:N0} đ · Chính thức: {(order.PhiChinhThuc ?? order.PhiGiaoHang):N0} đ).");
        if (order.SoTienCOD > 0)
            highlights.Add($"COD đơn hàng: {order.SoTienCOD:N0} đ (Đã thu: {(payment?.CodCollected ?? 0m):N0} đ).");

        var evidence = new List<CustomerEvidenceDto>
        {
            new("DonHang", $"Đơn {order.MaDonHang}", order.TrangThaiDonHang, $"Tạo lúc {order.ThoiGianTao:dd/MM/yyyy HH:mm}")
        };
        if (stock is not null)
            evidence.Add(new("TonKho", stock.KhoHang?.TenKho ?? stock.MaKhoHang, $"{stock.SoLuongKienHang} kiện ({stock.TrangThai})", stock.ThoiGianCapNhat.ToString("dd/MM/yyyy HH:mm")));
        if (latestTransfer is not null)
            evidence.Add(new("LenhChuyenKho", latestTransfer.MaLenhChuyen, latestTransfer.TrangThai, latestTransfer.ThoiGianTao.ToString("dd/MM/yyyy HH:mm")));
        if (latestJourney is not null)
            evidence.Add(new("HanhTrinhDonHang", latestJourney.MaHanhTrinh, $"{latestJourney.LoaiNhiemVu} · {latestJourney.TrangThai}", latestJourney.ThoiGianTiepNhan.ToString("dd/MM/yyyy HH:mm")));
        if (payment is not null)
            evidence.Add(new("ThanhToan", payment.MaThanhToan, $"COD dự kiến {(payment.CodExpected ?? 0m):N0} đ / Đã thu {(payment.CodCollected ?? 0m):N0} đ", payment.TrangThaiThanhToan ?? ""));

        var eta = await new SmartEtaService(db, clock).EstimateForOrderAsync(order, ct);
        if (!eta.IsTerminal)
        {
            var dateSpan = eta.EarliestDate.HasValue && eta.LatestDate.HasValue
                ? $" ({eta.EarliestDate.Value:dd/MM} – {eta.LatestDate.Value:dd/MM/yyyy})"
                : "";
            highlights.Add($"Dự kiến giao (Smart ETA): {eta.Label}{dateSpan} — {eta.Basis}");
            evidence.Add(new("SmartEtaService", "Dự báo thời gian giao", $"{eta.Label}{dateSpan}", eta.Basis));
        }

        var actions = new List<CustomerActionLinkDto> { new("Xem Đơn hàng của tôi", "Customer", "Orders") };
        if (order.TrangThaiXacNhanPhi == "Chờ xác nhận")
            actions.Add(new("Mở Xác nhận phí", "Customer", "Fees"));
        if (order.SoTienCOD > 0)
            actions.Add(new("Xem COD của tôi", "Cod", "Index"));

        return new CustomerAssistantAnswerDto(
            question, CustomerAssistantIntent.OrderDetail, $"Chi tiết đơn {order.MaDonHang}",
            false, false, now,
            $"Đơn hàng {order.MaDonHang} hiện ở trạng thái \"{order.TrangThaiDonHang}\". {explanation}",
            highlights, evidence, actions,
            [
                "Các đơn hàng đang vận chuyển của tôi",
                "Có đơn nào đang chờ xác nhận phí hoặc tạm giữ không?",
                "Tổng tiền COD các đơn của tôi hiện tại là bao nhiêu?"
            ]);
    }

    private async Task<CustomerAssistantAnswerDto> AnswerActiveOrdersAsync(
        string question, string customerId, DateTime now, CancellationToken ct)
    {
        var terminalStates = new[]
        {
            OrderStateMachine.GiaoThanhCong,
            DeliveryTaskKind.Returned,
            "Đã trả người gửi tại kho",
            "Từ chối tiếp nhận"
        };

        var activeOrders = await db.DonHangs.AsNoTracking()
            .Where(d => d.MaKhachHang == customerId && !terminalStates.Contains(d.TrangThaiDonHang))
            .OrderByDescending(d => d.ThoiGianTao)
            .Take(10)
            .Select(d => new { d.MaDonHang, d.TrangThaiDonHang, d.TenNguoiNhan, d.ThoiGianTao, d.SoTienCOD })
            .ToListAsync(ct);

        var totalActive = await db.DonHangs.AsNoTracking()
            .CountAsync(d => d.MaKhachHang == customerId && !terminalStates.Contains(d.TrangThaiDonHang), ct);

        var highlights = activeOrders.Count == 0
            ? new List<string> { "Tất cả đơn hàng của bạn hiện đã hoàn tất hoặc chưa phát sinh đơn mới." }
            : activeOrders.Select(d => $"{d.MaDonHang} ({d.TenNguoiNhan}): {d.TrangThaiDonHang} — {ExplainOrderStatus(d.TrangThaiDonHang)}").ToList();

        var evidence = activeOrders.Take(6)
            .Select(d => new CustomerEvidenceDto("DonHang", d.MaDonHang, d.TrangThaiDonHang, $"Tạo {d.ThoiGianTao:dd/MM/yyyy HH:mm}"))
            .ToList();
        if (evidence.Count == 0)
            evidence.Add(new("DonHang", "Đơn đang xử lý", "0 đơn", now.ToString("dd/MM/yyyy HH:mm")));

        return new CustomerAssistantAnswerDto(
            question, CustomerAssistantIntent.ActiveOrders, "Đơn hàng đang vận chuyển / xử lý",
            false, false, now,
            $"Bạn hiện có {totalActive} đơn hàng đang trong quá trình xử lý hoặc vận chuyển.",
            highlights, evidence,
            [new("Xem toàn bộ Đơn hàng của tôi", "Customer", "Orders")],
            activeOrders.Count > 0
                ? [$"Kiểm tra chi tiết đơn {activeOrders[0].MaDonHang}", "Có đơn nào đang chờ xác nhận phí hoặc tạm giữ không?"]
                : DefaultSuggestedQuestions.Take(2).ToList());
    }

    private async Task<CustomerAssistantAnswerDto> AnswerFeeAndHoldAsync(
        string question, string customerId, DateTime now, CancellationToken ct)
    {
        var pendingFee = await db.DonHangs.AsNoTracking()
            .Where(d => d.MaKhachHang == customerId && d.TrangThaiXacNhanPhi == "Chờ xác nhận")
            .OrderByDescending(d => d.ThoiGianTao)
            .Select(d => new { d.MaDonHang, d.PhiTamTinh, d.PhiChinhThuc, d.PhiGiaoHang, d.ThoiGianTao })
            .ToListAsync(ct);

        var heldOrders = await db.DonHangs.AsNoTracking()
            .Where(d => d.MaKhachHang == customerId && d.TrangThaiDonHang == WarehouseRules.Held)
            .OrderByDescending(d => d.ThoiGianTao)
            .Select(d => new { d.MaDonHang, d.LuuYXuLy, d.ThoiGianTao })
            .ToListAsync(ct);

        var highlights = new List<string>();
        if (pendingFee.Count == 0 && heldOrders.Count == 0)
        {
            highlights.Add("Không có đơn hàng nào của bạn đang chờ xác nhận phí hoặc bị tạm giữ tại kho.");
        }
        else
        {
            foreach (var f in pendingFee.Take(5))
                highlights.Add($"Chờ xác nhận phí – {f.MaDonHang}: phí tạm tính {f.PhiTamTinh:N0} đ → phí chính thức {(f.PhiChinhThuc ?? f.PhiGiaoHang):N0} đ. Vui lòng vào mục Xác nhận phí để duyệt tiếp tục giao.");
            foreach (var h in heldOrders.Take(5))
                highlights.Add($"Đang tạm giữ tại kho – {h.MaDonHang}: {(string.IsNullOrWhiteSpace(h.LuuYXuLy) ? "Kho đang kiểm định hoặc chờ xử lý phát sinh." : h.LuuYXuLy)}");
        }

        var evidence = new List<CustomerEvidenceDto>
        {
            new("DonHang", "Đơn chờ xác nhận phí", $"{pendingFee.Count} đơn", now.ToString("dd/MM/yyyy HH:mm")),
            new("DonHang", "Đơn đang tạm giữ tại kho", $"{heldOrders.Count} đơn", now.ToString("dd/MM/yyyy HH:mm"))
        };
        foreach (var f in pendingFee.Take(4))
            evidence.Add(new("DonHang (Phí)", f.MaDonHang, $"Tạm tính {f.PhiTamTinh:N0} đ → Chính thức {(f.PhiChinhThuc ?? f.PhiGiaoHang):N0} đ", f.ThoiGianTao.ToString("dd/MM/yyyy HH:mm")));

        return new CustomerAssistantAnswerDto(
            question, CustomerAssistantIntent.FeeAndHoldStatus, "Đơn chờ xác nhận phí & tạm giữ",
            false, false, now,
            $"Hiện có {pendingFee.Count} đơn đang chờ bạn xác nhận phí chính thức và {heldOrders.Count} đơn đang ở trạng thái tạm giữ tại kho.",
            highlights, evidence,
            [
                new("Mở Xác nhận phí", "Customer", "Fees"),
                new("Mở Đơn hàng của tôi", "Customer", "Orders")
            ],
            [
                "Các đơn hàng đang vận chuyển của tôi",
                "Tổng tiền COD các đơn của tôi hiện tại là bao nhiêu?"
            ]);
    }

    private async Task<CustomerAssistantAnswerDto> AnswerCodSummaryAsync(
        string question, string customerId, DateTime now, CancellationToken ct)
    {
        var codRows = await db.ThanhToans.AsNoTracking()
            .Where(t => t.DonHang != null && t.DonHang.MaKhachHang == customerId && t.CodExpected > 0)
            .Select(t => new { t.MaThanhToan, t.MaDonHang, Expected = t.CodExpected ?? 0m, Collected = t.CodCollected ?? 0m, t.TrangThaiThanhToan })
            .ToListAsync(ct);

        var totalExpected = codRows.Sum(x => x.Expected);
        var totalCollected = codRows.Sum(x => x.Collected);
        var remaining = Math.Max(0m, totalExpected - totalCollected);
        var settledCount = codRows.Count(x => x.Collected >= x.Expected);

        var highlights = new List<string>
        {
            $"Tổng số đơn phát sinh COD: {codRows.Count} đơn (đã thu đủ {settledCount} đơn).",
            $"Tổng COD dự kiến: {totalExpected:N0} đ · Đã thu: {totalCollected:N0} đ · Còn lại chưa thu đủ: {remaining:N0} đ."
        };

        var evidence = new List<CustomerEvidenceDto>
        {
            new("ThanhToan", "Tổng COD dự kiến", $"{totalExpected:N0} đ ({codRows.Count} đơn)", now.ToString("dd/MM/yyyy HH:mm")),
            new("ThanhToan", "Tổng COD đã thu", $"{totalCollected:N0} đ ({settledCount} đơn thu đủ)", now.ToString("dd/MM/yyyy HH:mm")),
            new("ThanhToan", "COD còn lại", $"{remaining:N0} đ", now.ToString("dd/MM/yyyy HH:mm"))
        };

        return new CustomerAssistantAnswerDto(
            question, CustomerAssistantIntent.CodSummary, "Tổng hợp tiền COD của bạn",
            false, false, now,
            $"Bạn có {codRows.Count} đơn COD với tổng dự kiến {totalExpected:N0} đ, đã thu {totalCollected:N0} đ và còn lại {remaining:N0} đ.",
            highlights, evidence,
            [
                new("Mở COD của tôi", "Cod", "Index"),
                new("Mở Đơn hàng của tôi", "Customer", "Orders")
            ],
            [
                "Thống kê tỷ lệ giao thành công và hoàn hàng của tôi",
                "Đơn hàng gần nhất của tôi đang ở đâu?"
            ]);
    }

    private async Task<CustomerAssistantAnswerDto> AnswerDeliverySummaryAsync(
        string question, string customerId, DateTime now, CancellationToken ct)
    {
        var orders = await db.DonHangs.AsNoTracking()
            .Where(d => d.MaKhachHang == customerId)
            .Select(d => new { d.TrangThaiDonHang, d.ThoiGianTao, d.NgayHoanThanh, d.SoLanGiaoKhach })
            .ToListAsync(ct);

        var total = orders.Count;
        var delivered = orders.Count(o => o.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong);
        var returned = orders.Count(o => o.TrangThaiDonHang is DeliveryTaskKind.Returned or "Đã trả người gửi tại kho");
        var inProgress = total - delivered - returned;
        var redelivered = orders.Count(o => o.SoLanGiaoKhach >= 2);
        var finished = delivered + returned;
        var successRate = finished > 0 ? Math.Round(delivered * 100m / finished, 1) : 0m;
        var returnRate = finished > 0 ? Math.Round(returned * 100m / finished, 1) : 0m;

        var durations = orders
            .Where(o => o.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong && o.NgayHoanThanh.HasValue && o.NgayHoanThanh.Value >= o.ThoiGianTao)
            .Select(o => (o.NgayHoanThanh!.Value - o.ThoiGianTao).TotalDays)
            .ToList();
        var avgDaysText = durations.Count > 0 ? $"{durations.Average():N1} ngày" : "Chưa đủ dữ liệu";

        var highlights = new List<string>
        {
            $"Tổng đơn đã gửi: {total} đơn (Giao thành công: {delivered}, Hoàn/trả người gửi: {returned}, Đang xử lý: {inProgress}).",
            $"Tỷ lệ giao thành công trên đơn đã kết thúc: {successRate:N1}% · Tỷ lệ hoàn hàng: {returnRate:N1}% · Đơn phải giao từ lần 2: {redelivered} đơn.",
            $"Thời gian giao thành công trung bình (từ tạo đơn đến hoàn tất): {avgDaysText}."
        };

        var evidence = new List<CustomerEvidenceDto>
        {
            new("DonHang", "Tổng đơn / Thành công / Hoàn", $"{total} / {delivered} ({successRate:N1}%) / {returned} ({returnRate:N1}%)", now.ToString("dd/MM/yyyy HH:mm")),
            new("DonHang", "Đơn giao lại (SoLanGiaoKhach ≥ 2)", $"{redelivered} đơn", now.ToString("dd/MM/yyyy HH:mm")),
            new("DonHang", "Thời gian giao trung bình", avgDaysText, $"Dựa trên {durations.Count} đơn hoàn tất")
        };

        return new CustomerAssistantAnswerDto(
            question, CustomerAssistantIntent.DeliverySummary, "Thống kê giao nhận của bạn",
            false, false, now,
            total == 0
                ? "Bạn chưa có đơn hàng nào để thống kê."
                : $"Trong tổng số {total} đơn đã gửi, có {delivered} đơn giao thành công ({successRate:N1}%), {returned} đơn hoàn ({returnRate:N1}%) và {inProgress} đơn đang xử lý.",
            highlights, evidence,
            [
                new("Mở Đơn hàng của tôi", "Customer", "Orders"),
                new("Mở COD của tôi", "Cod", "Index")
            ],
            [
                "Các đơn hàng đang vận chuyển của tôi",
                "Tổng tiền COD các đơn của tôi hiện tại là bao nhiêu?"
            ]);
    }

    internal static bool IsMutationRequest(string normalized) =>
        ContainsAny(normalized,
            "huy don", "xoa don", "sua dia chi", "doi dia chi", "xac nhan phi giup", "tu xac nhan",
            "tu choi phi giup", "tao don giup", "cap nhat giup", "sua don");

    internal static string ClassifyIntent(string normalized)
    {
        if (ContainsAny(normalized, "phi", "xac nhan phi", "tam giu", "phu phi", "kiem dinh"))
            return CustomerAssistantIntent.FeeAndHoldStatus;
        if (ContainsAny(normalized, "cod", "thu ho", "tien thu", "doi soat", "thanh toan"))
            return CustomerAssistantIntent.CodSummary;
        if (ContainsAny(normalized, "thong ke", "ty le", "hoan hang", "bao nhieu don", "tong so don", "lich su"))
            return CustomerAssistantIntent.DeliverySummary;
        if (ContainsAny(normalized, "dang o dau", "dang giao", "dang van chuyen", "chua giao", "tien do", "don hang", "theo doi"))
            return CustomerAssistantIntent.ActiveOrders;
        return CustomerAssistantIntent.ClarificationNeeded;
    }

    internal static string ExplainOrderStatus(string status) => status switch
    {
        OrderStateMachine.MoiTao => "Đơn vừa được tạo và đang chờ tiếp nhận vào kho.",
        OrderStateMachine.DaNhapKho => "Hàng đã nhập kho an toàn và đang chờ điều phối giao hoặc chuyển kho.",
        OrderStateMachine.ChoChuyenKho => "Đơn đã có lệnh chuyển sang kho gần khu vực người nhận, đang chờ xuất kho nguồn.",
        OrderStateMachine.DangChuyenKho => "Hàng đang được vận chuyển liên kho giữa các tỉnh/thành.",
        OrderStateMachine.SuCoChuyenKho => "Có chênh lệch kiểm đếm khi chuyển kho, Admin đang xử lý xác minh.",
        OrderStateMachine.DaPhanCong or OrderStateMachine.ChoShipperNhan or OrderStateMachine.ChoXuatPhat => "Đơn đã được phân công cho Shipper và chuẩn bị xuất phát đi giao.",
        OrderStateMachine.DangGiaoHang => "Shipper đang trên đường giao hàng tới người nhận.",
        OrderStateMachine.GiaoThanhCong => "Đơn hàng đã được giao thành công tới người nhận.",
        OrderStateMachine.GiaoThatBai => "Lần giao trước chưa thành công; kho sẽ lên lịch giao lại hoặc hoàn hàng theo quy định.",
        WarehouseRules.Held => "Đơn đang được tạm giữ tại kho để kiểm định hoặc chờ xác nhận phí.",
        DeliveryTaskKind.AwaitingSenderReturn or DeliveryTaskKind.AssignedReturn or DeliveryTaskKind.WaitingReturnReceipt or DeliveryTaskKind.ReadyReturn or DeliveryTaskKind.Returning => "Đơn đang trong quy trình hoàn trả về cho người gửi.",
        DeliveryTaskKind.Returned => "Đơn hàng đã được hoàn trả thành công về cho người gửi.",
        _ => "Đơn hàng đang được xử lý theo quy trình vận hành SDMS."
    };

    private static bool ContainsAny(string text, params string[] terms) =>
        terms.Any(term => text.Contains(term, StringComparison.Ordinal));

    private static CustomerAssistantAnswerDto BuildClarification(string question, DateTime now, string message) =>
        new(
            question,
            CustomerAssistantIntent.ClarificationNeeded,
            "Cần làm rõ thông tin tra cứu",
            IsClarification: true,
            IsMutationRefused: false,
            now,
            message,
            [
                "Trợ lý chỉ tra cứu trên các đơn hàng thuộc tài khoản của bạn và không suy đoán thông tin.",
                "Bạn có thể nhập trực tiếp mã đơn hàng (ví dụ: DMODH0001) hoặc chọn một câu hỏi gợi ý."
            ],
            [],
            [
                new("Mở Đơn hàng của tôi", "Customer", "Orders"),
                new("Mở Xác nhận phí", "Customer", "Fees")
            ],
            DefaultSuggestedQuestions.Take(4).ToList());
}
