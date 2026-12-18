// ============================================================================
// DemandForecastController.cs — Trang Dự báo nhu cầu đơn hàng (Admin) sử dụng ML.NET SSA.
// ============================================================================

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Services;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Admin)]
[ActiveOperationalEmployee]
[AutoValidateAntiforgeryToken]
public sealed class DemandForecastController(
    DemandForecastService service,
    ApplicationDbContext db,
    DeliveryShiftService shiftService,
    TimeProvider clock) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(string? warehouseId, CancellationToken cancellationToken)
    {
        var result = await service.GetAsync(warehouseId, cancellationToken);
        return result is null ? BadRequest("Kho không hợp lệ.") : View(result);
    }

    [HttpPost]
    public async Task<IActionResult> ApproveTransfer(
        string maDonHang,
        string maKhoDich,
        string maShipperLienKho,
        string? ghiChu,
        string? returnWarehouseId,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var adminId = await db.NhanViens
            .Where(n => n.UserId == userId && n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc")
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync(cancellationToken);
        if (adminId == null) return Forbid();

        var result = await WarehouseTransferService.CreateAsync(
            db, shiftService, adminId, maDonHang, maKhoDich, maShipperLienKho,
            string.IsNullOrWhiteSpace(ghiChu) ? "Điều chuyển theo đề xuất dự báo quá tải" : ghiChu,
            clock.GetLocalNow().DateTime, userId, enforceDestinationCapacity: true, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index), new { warehouseId = returnWarehouseId });
    }

    [HttpPost]
    public async Task<IActionResult> RejectRecommendation(
        string maKhoNguon,
        string? maKhoDich,
        string? maDonHang,
        string lyDo,
        string? returnWarehouseId,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var adminId = await db.NhanViens
            .Where(n => n.UserId == userId && n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc")
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync(cancellationToken);
        if (adminId == null) return Forbid();

        var result = await WarehouseTransferService.RejectRecommendationAsync(
            db, adminId, maKhoNguon, maKhoDich, maDonHang, lyDo,
            clock.GetLocalNow().DateTime, userId, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index), new { warehouseId = returnWarehouseId });
    }
}
