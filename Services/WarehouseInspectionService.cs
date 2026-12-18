// ============================================================================
// WarehouseInspectionService.cs — Nghiệp vụ kiểm định hàng hóa tại kho, chốt phí chính thức,
// tạm giữ hàng khi phí tăng chờ khách duyệt và trả hàng tại quầy.
// ============================================================================

using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed class WarehouseInspectionService(ApplicationDbContext db)
{
    public Task<string?> InspectAsync(InspectionInput input, string adminId) => ChangeAsync(input.MaDonHang, async order =>
    {
        input.GhiChu ??= "";
        input.LuuYXuLy ??= "";
        if (!await IsAdminAsync(adminId)) return "Chỉ Admin đang hoạt động được kiểm định.";
        if (!Validator.TryValidateObject(input, new ValidationContext(input), new List<ValidationResult>(), true)
            || !WarehouseRules.Classifications.ContainsKey(input.MaPhanLoaiHang)
            || !new[] { WarehouseRules.Pass, WarehouseRules.Hold, WarehouseRules.Reject }.Contains(input.KetQua))
            return "Thông tin kiểm định không hợp lệ; kiểm tra số kiện, khối lượng, bao bì và tình trạng.";
        if (input.PhienBan != order.PhienBanPhi)
        {
            var previous = await db.GoodsInspections.SingleOrDefaultAsync(i => i.MaDonHang == order.MaDonHang && i.PhienBan == input.PhienBan + 1);
            return previous != null && previous.MaNhanVien == adminId && previous.MaKhoHang == input.MaKhoHang
                && previous.SoKien == input.SoKien && previous.KhoiLuong == input.KhoiLuong && previous.KetQua == input.KetQua
                && previous.MaPhanLoaiHang == input.MaPhanLoaiHang && previous.BaoBi == input.BaoBi.Trim()
                && previous.TinhTrang == input.TinhTrang.Trim() && previous.GhiChu == input.GhiChu.Trim()
                && previous.LuuYXuLy == input.LuuYXuLy.Trim() && previous.DaGiuHang == input.DaGiuHang
                && order.PhienBanPhi == previous.PhienBan ? null : "Kiểm định đã thay đổi; tải lại trước khi xác nhận.";
        }
        if (order.TrangThaiDonHang != OrderStateMachine.MoiTao && order.TrangThaiDonHang != WarehouseRules.Held
            && order.TrangThaiDonHang != OrderStateMachine.DaNhapKho)
            return "Chỉ kiểm định đơn mới, hàng tạm giữ hoặc đơn trong kho chưa phân công.";
        if (await db.HanhTrinhDonHangs.AnyAsync(h => h.MaDonHang == order.MaDonHang && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai))
            || await db.LenhChuyenKhos.AnyAsync(l => l.MaDonHang == order.MaDonHang && WarehouseTransferState.ActiveStates.Contains(l.TrangThai)))
            return "Đơn còn nhiệm vụ đang hoạt động; thu hồi/bàn giao đúng quy trình trước khi kiểm định lại.";
        if (!await db.KhoHangs.AnyAsync(k => k.MaKhoHang == input.MaKhoHang && k.TrangThai == "Hoạt động")) return "Kho không hoạt động.";
        var stock = order.TonKhos.SingleOrDefault(t => t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock);
        if (stock != null && (stock.MaKhoHang != input.MaKhoHang || !input.DaGiuHang)) return "Hàng đang được kho giữ; không được xác nhận chưa tiếp nhận hoặc đổi kho.";
        if (input.KetQua != WarehouseRules.Reject && !input.DaGiuHang) return "Chỉ từ chối tại quầy mới được xác nhận kho chưa giữ hàng.";
        if (input.DaGiuHang && (input.SoKien <= 0 || input.KhoiLuong <= 0 || decimal.Round(input.KhoiLuong, 2) != input.KhoiLuong))
            return "Hàng đã giữ cần số kiện và khối lượng thực tế dương, tối đa 2 chữ số thập phân.";
        if ((input.KetQua != WarehouseRules.Pass || (stock != null && stock.SoLuongKienHang != input.SoKien)) && string.IsNullOrWhiteSpace(input.GhiChu))
            return "Cần ghi chú nguyên nhân tạm giữ, từ chối hoặc sai lệch số kiện.";
        if (input.MaPhanLoaiHang == WarehouseRules.Prohibited && input.KetQua == WarehouseRules.Pass) return "Hàng không được phép vận chuyển không thể đạt kiểm định.";
        if (order.TrangThaiDonHang == WarehouseRules.Held && input.KetQua == WarehouseRules.Pass && string.IsNullOrWhiteSpace(input.GhiChu))
            return "Cần ghi nhận cách xử lý ngoại lệ trước khi giải phóng hàng tạm giữ.";
        if (input.KetQua == WarehouseRules.Pass && input.MaPhanLoaiHang != "XL_THUONG" && string.IsNullOrWhiteSpace(input.LuuYXuLy))
            return "Hàng đặc thù cần lưu ý xử lý trước khi vận chuyển.";
        if (order.TrangThaiXacNhanPhi == WarehouseRules.Declined) return "Khách đã từ chối phí; cần trả hàng tại kho.";

        var inspection = new GoodsInspection { MaKiemDinh = Id("KD"), MaDonHang = order.MaDonHang, MaNhanVien = adminId,
            MaKhoHang = input.MaKhoHang, MaPhanLoaiHang = input.MaPhanLoaiHang, SoKien = input.SoKien, KhoiLuong = input.KhoiLuong,
            BaoBi = input.BaoBi.Trim(), TinhTrang = input.TinhTrang.Trim(), KetQua = input.KetQua, GhiChu = input.GhiChu.Trim(),
            LuuYXuLy = input.LuuYXuLy.Trim(), DaGiuHang = input.DaGiuHang, PhienBan = ++order.PhienBanPhi };
        db.GoodsInspections.Add(inspection);
        order.MaPhanLoaiHang = input.MaPhanLoaiHang;
        order.LuuYXuLy = input.LuuYXuLy.Trim();
        if (input.DaGiuHang)
        {
            if (stock == null)
            {
                stock = order.TonKhos.SingleOrDefault(t => t.MaKhoHang == input.MaKhoHang);
                if (stock != null) return "Lịch sử tồn kho cần đối chiếu trước khi nhập lại.";
                stock = new TonKho { MaDonHang = order.MaDonHang, MaKhoHang = input.MaKhoHang };
                db.TonKhos.Add(stock);
                db.NhapKhos.Add(new NhapKho { MaNhapKho = Id("NK"), MaDonHang = order.MaDonHang, MaKhoHang = input.MaKhoHang,
                    MaNhanVien = adminId, SoLuongKienHang = input.SoKien, KhoiLuongThucTe = input.KhoiLuong,
                    ViTriLuuTru = input.ViTri.Trim(), TrangThaiKho = input.KetQua == WarehouseRules.Pass ? "Đã nhập kho" : WarehouseRules.Held,
                    TinhTrangDonHang = input.TinhTrang.Trim() });
            }
            stock.SoLuongKienHang = input.SoKien; stock.KhoiLuongThucTe = input.KhoiLuong;
            stock.ViTriLuuTru = input.ViTri.Trim(); stock.ThoiGianCapNhat = DateTime.Now;
            stock.TrangThai = input.KetQua == WarehouseRules.Pass ? "Trong kho" : WarehouseRules.HoldStock;
        }
        if (input.KetQua == WarehouseRules.Pass)
        {
            var sender = order.KhachHang?.DiaChi ?? "TP. Hồ Chí Minh";
            var receiver = order.DiaChiNguoiNhan ?? "TP. Hồ Chí Minh";
            var legacy = order.PhiTamTinh == null;
            var frozen = legacy || order.SoLanGiaoKhach > 0;
            var fee = frozen ? order.PhiGiaoHang : ShippingFeeService.Calculate(sender, receiver, input.KhoiLuong);
            order.KhoiLuongKhaiBao ??= order.TongKhoiLuong;
            order.KhoiLuongThucTe = input.KhoiLuong; order.KhoiLuongTinhCuoc = input.KhoiLuong;
            order.PhiChinhThuc = fee; order.PhiGiaoHang = fee;
            order.TrangThaiXacNhanPhi = !frozen && fee > order.PhiTamTinh ? WarehouseRules.AwaitingApproval
                : frozen && order.TrangThaiXacNhanPhi == WarehouseRules.Accepted ? WarehouseRules.Accepted : WarehouseRules.NotRequired;
            order.ThoiGianXacNhanPhi = null;
            order.CanCuTinhPhi = JsonSerializer.Serialize(new { policy = legacy ? "Legacy-fee-unchanged" : frozen ? "Delivery-fee-frozen-after-attempt" : "SDMS-existing-v1", sender, receiver,
                declaredKg = order.KhoiLuongKhaiBao, actualKg = input.KhoiLuong, chargeableKg = input.KhoiLuong,
                estimated = order.PhiTamTinh, official = fee, classificationSurcharge = 0, closedAt = DateTime.Now },
                new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All) });
            inspection.PhiChinhThuc = fee; inspection.CanCuTinhPhi = order.CanCuTinhPhi;
            order.TrangThaiDonHang = OrderStateMachine.DaNhapKho;
        }
        else
        {
            order.KhoiLuongThucTe = input.DaGiuHang ? input.KhoiLuong : null;
            order.TrangThaiXacNhanPhi = WarehouseRules.AwaitingInspection;
            order.TrangThaiDonHang = !input.DaGiuHang ? WarehouseRules.Refused
                : input.KetQua == WarehouseRules.Reject ? WarehouseRules.AwaitingSender : WarehouseRules.Held;
            if (!input.DaGiuHang) order.NgayHoanThanh = DateTime.Now;
        }
        Audit(adminId, "Kiểm định hàng", $"{order.MaDonHang}; {inspection.MaKiemDinh}; {input.KetQua}");
        return null;
    });

    public Task<string?> DecideFeeAsync(string orderId, string customerUserId, int revision, bool accept) => ChangeAsync(orderId, order =>
    {
        if (order.KhachHang?.UserId != customerUserId) return Task.FromResult<string?>("Không tìm thấy đơn thuộc tài khoản của bạn.");
        var target = accept ? WarehouseRules.Accepted : WarehouseRules.Declined;
        if (revision != order.PhienBanPhi) return Task.FromResult<string?>("Mức phí đã thay đổi; xem lại phí mới nhất.");
        if (order.TrangThaiXacNhanPhi == target) return Task.FromResult<string?>(null);
        if (order.TrangThaiXacNhanPhi != WarehouseRules.AwaitingApproval || order.TrangThaiDonHang != OrderStateMachine.DaNhapKho)
            return Task.FromResult<string?>("Đơn không còn chờ xác nhận phí.");
        var stock = order.TonKhos.SingleOrDefault(t => t.TrangThai == "Trong kho");
        if (stock == null) return Task.FromResult<string?>("Không tìm thấy tồn kho phù hợp.");
        order.TrangThaiXacNhanPhi = target; order.ThoiGianXacNhanPhi = DateTime.Now;
        if (!accept) { stock.TrangThai = WarehouseRules.HoldStock; order.TrangThaiDonHang = WarehouseRules.AwaitingSender; }
        db.NhatKyHeThongs.Add(new NhatKyHeThong { MaNhatKy = Id("LOG"), HanhDong = accept ? "Khách chấp thuận phí" : "Khách từ chối phí",
            UserId = customerUserId, DuLieuTacDong = $"{orderId}; v{revision}; {order.PhiChinhThuc}", ThoiGian = DateTime.Now });
        return Task.FromResult<string?>(null);
    });

    public Task<string?> ReturnAtCounterAsync(string orderId, string adminId, int actual, string note) => ChangeAsync(orderId, async order =>
    {
        if (!await IsAdminAsync(adminId)) return "Chỉ Admin được xác nhận trả tại kho.";
        if (string.IsNullOrWhiteSpace(note) || note.Length > 255 || actual <= 0) return "Cần số kiện dương và ghi chú người nhận lại/biên nhận (tối đa 255 ký tự).";
        if (order.TrangThaiDonHang == WarehouseRules.Returned) return null;
        if (order.TrangThaiDonHang != WarehouseRules.Held && order.TrangThaiDonHang != WarehouseRules.AwaitingSender) return "Đơn không thuộc hàng tạm giữ/chờ trả tại kho.";
        var stock = order.TonKhos.SingleOrDefault(t => t.TrangThai == WarehouseRules.HoldStock);
        if (stock == null || stock.SoLuongKienHang != actual) return "Số kiện trả không khớp số kiện đang giữ; cần đối chiếu ngoại lệ trước.";
        stock.TrangThai = "Đã trả người gửi"; stock.ThoiGianCapNhat = DateTime.Now;
        order.TrangThaiDonHang = WarehouseRules.Returned;
        order.NgayHoanThanh = DateTime.Now;
        db.XuatKhos.Add(new XuatKho { MaXuatKho = Id("XK"), MaDonHang = orderId, MaKhoHang = stock.MaKhoHang,
            MaNhanVien = adminId, SoLuongKienHang = actual, TrangThai = "Trả người gửi tại kho", GhiChu = note.Trim() });
        Audit(adminId, "Trả hàng tại kho", $"{orderId}; {actual}; {note}");
        return null;
    });

    private async Task<string?> ChangeAsync(string id, Func<DonHang, Task<string?>> action)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 20) return "Mã đơn không hợp lệ.";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var order = await db.DonHangs.FromSqlInterpolated($"SELECT * FROM [DonHang] WITH (UPDLOCK,HOLDLOCK) WHERE [MaDonHang]={id}").SingleOrDefaultAsync();
            if (order == null) return "Không tìm thấy đơn.";
            await db.Entry(order).Collection(o => o.TonKhos).LoadAsync();
            await db.Entry(order).Reference(o => o.KhachHang).LoadAsync();
            var error = await action(order);
            if (error != null) return error;
            await db.SaveChangesAsync(); await tx.CommitAsync(); return null;
        }
        catch (Exception error) when (error is DbUpdateException || error is SqlException { Number: 1205 })
        { return "Dữ liệu vừa thay đổi; tải lại và kiểm tra kết quả trước khi gửi lại."; }
    }
    private Task<bool> IsAdminAsync(string id) => db.NhanViens.AnyAsync(n => n.MaNhanVien == id && n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc");
    private static string Id(string prefix) => prefix + Guid.NewGuid().ToString("N")[..(20 - prefix.Length)].ToUpperInvariant();
    private void Audit(string admin, string action, string data) => db.NhatKyHeThongs.Add(new NhatKyHeThong
    { MaNhatKy = Id("LOG"), MaNhanVien = admin, HanhDong = action, DuLieuTacDong = data.Length <= 100 ? data : data[..100], ThoiGian = DateTime.Now });
}
