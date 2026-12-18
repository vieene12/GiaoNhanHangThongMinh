// ============================================================================
// ShipperTaskAccess.cs — Quy tắc kiểm tra quyền truy cập và ràng buộc giữ hàng liên kho của Shipper.
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public static class ShipperTaskAccess
{
    // Both task types lock the employee row before changing custody.
    public static Task<NhanVien?> LockAsync(ApplicationDbContext db, string employeeId) =>
        db.NhanViens.FromSqlInterpolated($"SELECT * FROM [NhanVien] WITH (UPDLOCK, HOLDLOCK) WHERE [MaNhanVien] = {employeeId}")
            .SingleOrDefaultAsync();

    public static Task<bool> HasTransferCustodyAsync(ApplicationDbContext db, string employeeId) =>
        db.LenhChuyenKhos.AnyAsync(l => l.MaShipperLienKho == employeeId
            && l.ThoiGianNhanVanChuyen != null && WarehouseTransferState.ActiveStates.Contains(l.TrangThai));

    public static Task<bool> HasDeliveryCustodyAsync(ApplicationDbContext db, string employeeId) =>
        db.HanhTrinhDonHangs.AnyAsync(h => h.MaNhanVien == employeeId
            && (h.TrangThai == DeliveryJourneyState.Received || h.TrangThai == DeliveryJourneyState.Delivering
                || ((h.TrangThai == DeliveryJourneyState.Failed || h.TrangThai == DeliveryTaskKind.ReturnFailed)
                    && h.TrangThaiXuLyThatBai != FailedDeliveryResolutionState.Returned)));

    public static Task<bool> HasBlockingDiscrepancyAsync(ApplicationDbContext db, string orderId) =>
        db.SaiLechBanGiaos.AnyAsync(s => s.LenhChuyenKho!.MaDonHang == orderId
            && (s.TrangThai != WarehouseTransferWorkflow.Resolved
                || (s.ChenhLech < 0 && (s.MaNguoiXuLy == null || s.ThoiGianXuLy == null
                    || s.HuongXuLy == null || s.HuongXuLy.Trim() == ""))));
}
