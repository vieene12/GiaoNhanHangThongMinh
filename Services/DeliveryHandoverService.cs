// ============================================================================
// DeliveryHandoverService.cs — Dịch vụ xuất kho bàn giao cho Shipper và thu hồi/hoàn kho khi giao thất bại.
// ============================================================================

using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed class DeliveryHandoverService(ApplicationDbContext db, DeliveryShiftService shifts)
{
    private IQueryable<HanhTrinhDonHang> Journeys => db.HanhTrinhDonHangs
        .Include(h => h.DonHang).ThenInclude(o => o!.TonKhos);

    public async Task<string?> ExportAsync(string journeyId, string adminId)
    {
        // Resolve ownership before Serializable so waiting on the employee holds no journey read lock.
        var ownerId = await db.HanhTrinhDonHangs.Where(h => h.MaHanhTrinh == journeyId)
            .Select(h => h.MaNhanVien).FirstOrDefaultAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            if (!await IsAdminAsync(adminId)) return "Chỉ Admin đang hoạt động được xác nhận xuất kho.";
            if (ownerId == null) return "Không tìm thấy hành trình.";
            await ShipperTaskAccess.LockAsync(db, ownerId);
            var journey = await Journeys.SingleAsync(h => h.MaHanhTrinh == journeyId);
            if (journey.MaNhanVien != ownerId) return "Nhiệm vụ vừa thay đổi; tải lại trước khi xác nhận xuất kho.";
            var export = await db.XuatKhos.SingleOrDefaultAsync(x => x.MaHanhTrinh == journeyId);
            if (export != null)
                return journey.TrangThai == DeliveryJourneyState.WaitingForPickup
                    && journey.DonHang?.TrangThaiDonHang == DeliveryTaskKind.WaitingReceipt(journey)
                    ? null : "Hành trình đã có phiếu xuất; không được xuất lại.";

            var stock = journey.DonHang?.TonKhos.SingleOrDefault(t => t.TrangThai == "Trong kho");
            if (journey.DonHang == null || !WarehouseRules.CanExport(journey.DonHang))
                return "Chưa đủ điều kiện kiểm định/phí hoặc khách chưa chấp thuận phí tăng.";
            if (journey.TrangThai != DeliveryJourneyState.WaitingForExport
                || journey.DonHang?.TrangThaiDonHang != DeliveryTaskKind.Assigned(journey)
                || stock == null || stock.SoLuongKienHang <= 0)
                return "Trạng thái phân công hoặc tồn kho không cho phép xuất.";
            var error = await shifts.ValidatePickupAsync(journey, DateTime.Now);
            if (error != null) return error;
            if (!await HasWarehouseAssignmentAsync(ownerId, stock.MaKhoHang))
                return "Shipper chưa được phân công nhận hàng tại kho này.";
            if (await ShipperTaskAccess.HasTransferCustodyAsync(db, ownerId)
                || await ShipperTaskAccess.HasBlockingDiscrepancyAsync(db, journey.MaDonHang))
                return "Shipper đang giữ hàng liên kho hoặc đơn còn sai lệch chưa xử lý hợp lệ.";

            var now = DateTime.Now;
            stock.TrangThai = "Đã xuất";
            stock.ThoiGianCapNhat = now;
            journey.DonHang.TrangThaiDonHang = DeliveryTaskKind.WaitingReceipt(journey);
            journey.TrangThai = DeliveryJourneyState.WaitingForPickup;
            db.XuatKhos.Add(new XuatKho
            {
                MaXuatKho = "XK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                MaDonHang = journey.MaDonHang, MaKhoHang = stock.MaKhoHang,
                MaNhanVien = adminId, MaHanhTrinh = journeyId, ThoiGianXuat = now,
                SoLuongKienHang = stock.SoLuongKienHang, TrangThai = "Đã xác nhận xuất"
            });
            AddAudit(adminId, "Admin xác nhận xuất giao khách", journeyId);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (Exception error) when (error is DbUpdateException || error is SqlException { Number: 1205 })
        {
            return "Dữ liệu vừa thay đổi; tải lại trước khi xác nhận xuất kho.";
        }
    }

    public async Task<string?> ReceiveAsync(string journeyId, string shipperId, int actual)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var employee = await ShipperTaskAccess.LockAsync(db, shipperId);
            if (employee?.ChucVu != RoleNames.Shipper || employee.TrangThaiLamViec != "Đang làm việc")
                return "Tài khoản không có quyền nhận nhiệm vụ Shipper.";
            var journey = await Journeys.SingleOrDefaultAsync(h => h.MaHanhTrinh == journeyId && h.MaNhanVien == shipperId);
            if (journey?.DonHang == null) return "Không tìm thấy nhiệm vụ được phân công cho bạn.";
            if (journey.LyDoTuChoiNhan != null || !WarehouseRules.CanExport(journey.DonHang))
                return "Nhiệm vụ đang chờ Admin xử lý từ chối nhận/kiểm định/phí.";
            var export = await db.XuatKhos.SingleOrDefaultAsync(x => x.MaHanhTrinh == journeyId);
            if (export == null) return "Chờ Admin xác nhận xuất kho trước khi nhận hàng.";
            if (actual <= 0 || actual != export.SoLuongKienHang)
                return "Số kiện thực nhận phải bằng phiếu xuất. Có thiếu/thừa kiện phải báo Admin, không xác nhận nhận đủ.";
            if (journey.TrangThai == DeliveryJourneyState.Received && journey.SoKienThucNhan == actual) return null;
            if (!DeliveryJourneyState.IsWaitingForPickup(journey.TrangThai)
                || journey.DonHang.TrangThaiDonHang != DeliveryTaskKind.WaitingReceipt(journey)
                || journey.DonHang.TonKhos.Any(t => t.TrangThai == "Trong kho")
                || !journey.DonHang.TonKhos.Any(t => t.MaKhoHang == export.MaKhoHang && t.TrangThai == "Đã xuất"))
                return "Trạng thái đơn, hành trình hoặc chứng từ xuất không đồng bộ.";
            var error = await shifts.ValidatePickupAsync(journey, DateTime.Now);
            if (error != null) return error;
            if (!await HasWarehouseAssignmentAsync(shipperId, export.MaKhoHang)) return "Kho không thuộc phân công nhận hàng của bạn.";
            if (await ShipperTaskAccess.HasTransferCustodyAsync(db, shipperId)
                || await ShipperTaskAccess.HasBlockingDiscrepancyAsync(db, journey.MaDonHang))
                return "Còn nhiệm vụ liên kho đang giữ hàng hoặc sai lệch chưa được xử lý hợp lệ.";

            journey.TrangThai = DeliveryJourneyState.Received;
            journey.DonHang.TrangThaiDonHang = DeliveryTaskKind.Ready(journey);
            journey.ThoiGianNhanHang = DateTime.Now;
            journey.SoKienThucNhan = actual;
            AddAudit(shipperId, "Shipper xác nhận nhận hàng", $"{journeyId}; Kiện: {actual}");
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (Exception error) when (error is DbUpdateException || error is SqlException { Number: 1205 })
        {
            return "Dữ liệu vừa thay đổi; tải lại trước khi xác nhận nhận hàng.";
        }
    }

    public async Task<string?> RecallAsync(string journeyId, string adminId, int actual, string? note = null)
    {
        var ownerId = await db.HanhTrinhDonHangs.Where(h => h.MaHanhTrinh == journeyId)
            .Select(h => h.MaNhanVien).FirstOrDefaultAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            if (!await IsAdminAsync(adminId)) return "Chỉ Admin được xác nhận nhập lại kho.";
            if (ownerId == null) return "Không tìm thấy hành trình.";
            await ShipperTaskAccess.LockAsync(db, ownerId);
            var journey = await Journeys.Include(h => h.DotGiaoHang).ThenInclude(b => b!.HanhTrinhDonHangs)
                .SingleOrDefaultAsync(h => h.MaHanhTrinh == journeyId);
            if (journey?.DonHang == null) return "Không tìm thấy hành trình.";
            if (journey.MaNhanVien != ownerId) return "Nhiệm vụ vừa thay đổi; tải lại trước khi nhập lại kho.";
            if (journey.TrangThai == DeliveryJourneyState.Withdrawn)
                return await db.NhapKhos.AnyAsync(n => n.MaHanhTrinhThuHoi == journeyId) ? null : "Phân công đã thu hồi trước đó.";
            var export = await db.XuatKhos.SingleOrDefaultAsync(x => x.MaHanhTrinh == journeyId);
            if (export == null || actual < 0 || actual > 100000
                || !DeliveryJourneyState.IsWaitingForPickup(journey.TrangThai)
                || journey.DonHang.TrangThaiDonHang != DeliveryTaskKind.WaitingReceipt(journey))
                return "Chỉ thu hồi phiếu xuất chưa được Shipper nhận. Hàng đã nhận cần luồng bàn giao riêng.";
            if (note?.Length > 255 || (actual != export.SoLuongKienHang && string.IsNullOrWhiteSpace(note)
                && string.IsNullOrWhiteSpace(journey.LyDoTuChoiNhan)))
                return "Thu hồi sai lệch cần ghi chú kiểm đếm hoặc báo cáo từ chối nhận của Shipper.";
            var stock = journey.DonHang.TonKhos.SingleOrDefault(t => t.MaKhoHang == export.MaKhoHang);
            if (stock?.TrangThai != "Đã xuất" || journey.DonHang.TonKhos.Any(t => t.TrangThai == "Trong kho"))
                return "Tồn kho không phù hợp để nhập lại.";
            stock.TrangThai = actual == export.SoLuongKienHang ? "Trong kho" : WarehouseRules.HoldStock;
            stock.SoLuongKienHang = actual;
            stock.ThoiGianCapNhat = DateTime.Now;
            journey.TrangThai = DeliveryJourneyState.Withdrawn;
            journey.ThoiGianHoanThanh = DateTime.Now;
            journey.DonHang.TrangThaiDonHang = actual == export.SoLuongKienHang
                ? (DeliveryTaskKind.IsReturn(journey) ? DeliveryTaskKind.AwaitingSenderReturn : OrderStateMachine.DaNhapKho) : WarehouseRules.Held;
            db.NhapKhos.Add(new NhapKho
            {
                MaNhapKho = "NK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                MaDonHang = journey.MaDonHang, MaKhoHang = stock.MaKhoHang, MaNhanVien = adminId,
                MaHanhTrinhThuHoi = journeyId, SoLuongKienHang = actual, KhoiLuongThucTe = actual == export.SoLuongKienHang ? stock.KhoiLuongThucTe : null,
                TinhTrangDonHang = note ?? journey.LyDoTuChoiNhan,
                ViTriLuuTru = stock.ViTriLuuTru, TrangThaiKho = actual == export.SoLuongKienHang ? "Thu hồi trước bàn giao" : "Thu hồi sai lệch, tạm giữ"
            });
            if (journey.DotGiaoHang is { TrangThai: DeliveryBatchState.Open } batch
                && batch.HanhTrinhDonHangs.All(h => h.TrangThai == DeliveryJourneyState.Withdrawn))
            {
                batch.TrangThai = DeliveryBatchState.Completed;
                batch.ThoiGianDong = DateTime.Now;
            }
            AddAudit(adminId, "Thu hồi xuất chưa bàn giao", journeyId);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (Exception error) when (error is DbUpdateException || error is SqlException { Number: 1205 })
        {
            return "Dữ liệu vừa thay đổi; tải lại trước khi nhập lại kho.";
        }
    }

    public async Task<string?> VerifyLegacyCountAsync(string journeyId, string adminId, int actual)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (!await IsAdminAsync(adminId)) return "Chỉ Admin được đối chiếu số kiện lịch sử.";
        var journey = await db.HanhTrinhDonHangs.SingleOrDefaultAsync(h => h.MaHanhTrinh == journeyId);
        var export = await db.XuatKhos.SingleOrDefaultAsync(x => x.MaHanhTrinh == journeyId);
        if (journey == null || export == null || actual <= 0 || actual != export.SoLuongKienHang
            || (journey.TrangThai != DeliveryJourneyState.Received && journey.TrangThai != DeliveryJourneyState.Delivering)
            || (journey.SoKienThucNhan != null && journey.SoKienThucNhan != actual))
            return "Chỉ đối chiếu nhiệm vụ cũ đã nhận/đang giao theo đủ số kiện phiếu xuất.";
        if (journey.SoKienThucNhan == actual) return null;
        journey.SoKienThucNhan = actual;
        AddAudit(adminId, "Đối chiếu kiện đã bàn giao cũ", journeyId);
        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (DbUpdateException)
        {
            return "Dữ liệu vừa thay đổi; tải lại trước khi đối chiếu kiện lịch sử.";
        }
    }

    public async Task<string?> RefusePickupAsync(string journeyId, string shipperId, int actual, string reason)
    {
        if (actual < 0 || actual > 100000 || string.IsNullOrWhiteSpace(reason) || reason.Length > 255)
            return "Nhập số kiện kiểm đếm và lý do từ chối nhận (tối đa 255 ký tự).";
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        try
        {
            var employee = await ShipperTaskAccess.LockAsync(db, shipperId);
            if (employee?.ChucVu != RoleNames.Shipper || employee.TrangThaiLamViec != "Đang làm việc") return "Tài khoản Shipper không hoạt động.";
            var journey = await db.HanhTrinhDonHangs.SingleOrDefaultAsync(h => h.MaHanhTrinh == journeyId && h.MaNhanVien == shipperId);
            if (journey == null || !DeliveryJourneyState.IsWaitingForPickup(journey.TrangThai)
                || !await db.XuatKhos.AnyAsync(x => x.MaHanhTrinh == journeyId)) return "Không có nhiệm vụ chờ bạn nhận.";
            if (journey.LyDoTuChoiNhan == reason.Trim() && journey.SoKienTuChoiNhan == actual) return null;
            if (journey.LyDoTuChoiNhan != null) return "Đã báo Admin; cần đối chiếu và thu hồi phiếu xuất trước.";
            journey.LyDoTuChoiNhan = reason.Trim(); journey.SoKienTuChoiNhan = actual; journey.ThoiGianTuChoiNhan = DateTime.Now;
            AddAudit(shipperId, "Từ chối nhận giao khách", journeyId);
            await db.SaveChangesAsync(); await tx.CommitAsync(); return null;
        }
        catch (Exception error) when (error is DbUpdateException || error is SqlException { Number: 1205 })
        { return "Dữ liệu vừa thay đổi; tải lại để kiểm tra báo cáo từ chối nhận."; }
    }

    private Task<bool> IsAdminAsync(string id) => db.NhanViens.AnyAsync(n => n.MaNhanVien == id
        && n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc");

    private Task<bool> HasWarehouseAssignmentAsync(string id, string warehouse) => db.PhanCongKhos.AnyAsync(p =>
        p.MaNhanVien == id && p.MaKhoHang == warehouse && p.TrangThai == "Hoạt động"
        && p.NgayBatDau <= DateTime.Now && (p.NgayKetThuc == null || p.NgayKetThuc >= DateTime.Now));

    private void AddAudit(string employeeId, string action, string data) => db.NhatKyHeThongs.Add(new NhatKyHeThong
    {
        MaNhatKy = "LOG" + Guid.NewGuid().ToString("N")[..17].ToUpperInvariant(),
        MaNhanVien = employeeId, HanhDong = action, DuLieuTacDong = data, ThoiGian = DateTime.Now
    });
}
