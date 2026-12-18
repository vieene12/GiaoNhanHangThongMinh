// ============================================================================
// InterWarehouseController.cs — Màn hình thực thi lệnh chuyển kho liên kho cho Shipper:
// nhận hàng tại kho nguồn, ghi nhận sai lệch nếu có và bàn giao tại kho đích.
// ============================================================================

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using System.Security.Claims;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Shipper)]
[ActiveOperationalEmployee]
[AutoValidateAntiforgeryToken]
public class InterWarehouseController : Controller
{
    private readonly ApplicationDbContext _context;

    public InterWarehouseController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index(bool history = false)
    {
        var employeeId = await _context.NhanViens
            .Where(n => n.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier)
                && n.ChucVu == RoleNames.Shipper
                && n.TrangThaiLamViec == "Đang làm việc")
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (employeeId == null) return Forbid();

        ViewBag.History = history;
        var transfers = await _context.LenhChuyenKhos
            .Include(l => l.DonHang)
            .Include(l => l.KhoNguon)
            .Include(l => l.KhoDich)
            .Include(l => l.SaiLechBanGiaos)
            .Where(l => l.MaShipperLienKho == employeeId
                && (history ? !WarehouseTransferState.ActiveStates.Contains(l.TrangThai)
                    : WarehouseTransferState.ActiveStates.Contains(l.TrangThai)))
            .OrderByDescending(l => l.ThoiGianTao)
            .ToListAsync();
        return View(transfers);
    }

    [HttpPost]
    public async Task<IActionResult> AcceptTransfer(string maDonHang, int? soKienThucNhan, string? moTa)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(maDonHang) || maDonHang.Trim().Length > 20
            || soKienThucNhan is null or < 0 || moTa?.Length > 255)
        {
            TempData["Error"] = "Mã đơn hàng, số kiện thực nhận hoặc mô tả không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }
        maDonHang = maDonHang.Trim();

        var employee = await GetCurrentEmployeeAsync();
        if (employee == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        await ShipperTaskAccess.LockAsync(_context, employee.MaNhanVien);
        if (await ShipperTaskAccess.HasDeliveryCustodyAsync(_context, employee.MaNhanVien)
            || await _context.TaskHandovers.AnyAsync(b => b.MaShipperNhan == employee.MaNhanVien && TaskHandoverState.Active.Contains(b.TrangThai)))
        {
            TempData["Error"] = "Bạn còn giữ hàng giao khách; hoàn tất bàn giao trước khi nhận liên kho.";
            return RedirectToAction(nameof(Index));
        }
        var transfer = await _context.LenhChuyenKhos.Include(l => l.DonHang).Include(l => l.SaiLechBanGiaos).FirstOrDefaultAsync(l =>
            l.MaDonHang == maDonHang
            && l.MaShipperLienKho == employee.MaNhanVien
            && l.TrangThai == WarehouseTransferState.WaitingForCarrierPickup);
        if (transfer?.SoKienXuat is null or <= 0
            || transfer.DonHang?.TrangThaiDonHang != OrderStateMachine.DangChuyenKho)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không tìm thấy lệnh đã xuất kho đang chờ bạn nhận.";
            return RedirectToAction(nameof(Index));
        }

        var shifts = new DeliveryShiftService(_context);
        var shift = transfer.MaPhanCongCa == null
            ? await shifts.FindActiveAssignmentAsync(employee.MaNhanVien, DateTime.Now)
            : await _context.PhanCongCas.Include(p => p.CaLamViec)
                .SingleOrDefaultAsync(p => p.MaPhanCongCa == transfer.MaPhanCongCa);
        if (shift == null || shift.MaNhanVien != employee.MaNhanVien
            || !DeliveryShiftService.CanReceiveNewTask(shift, DateTime.Now))
        {
            TempData["Error"] = "Cần ca được Admin phân công đang hiệu lực để nhận nhiệm vụ liên kho.";
            return RedirectToAction(nameof(Index));
        }
        if (await _context.LenhChuyenKhos.AnyAsync(l => l.MaShipperLienKho == employee.MaNhanVien
            && l.ThoiGianNhanVanChuyen != null && WarehouseTransferState.ActiveStates.Contains(l.TrangThai)
            && (l.MaKhoNguon != transfer.MaKhoNguon || l.MaKhoDich != transfer.MaKhoDich)))
        {
            TempData["Error"] = "Bạn đang giữ hàng trên chặng liên kho khác.";
            return RedirectToAction(nameof(Index));
        }
        transfer.MaPhanCongCa = shift.MaPhanCongCa;

        var error = WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Pickup, soKienThucNhan.Value, moTa);
        if (error != null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }
        AddAudit(employee.MaNhanVien, "Nhận vận chuyển liên kho", $"Lệnh: {transfer.MaLenhChuyen}; Nhận: {soKienThucNhan}; Xuất: {transfer.SoKienXuat}");
        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = transfer.TrangThai == WarehouseTransferState.InTransit
                ? "Đã xác nhận số kiện thực nhận để vận chuyển."
                : "Đã ghi nhận sai lệch lúc nhận hàng; chờ Admin xử lý trước khi vận chuyển.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Lệnh vừa được nhận bởi thao tác khác.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ConfirmHandover(string maDonHang, int? soKienThucNhan, string? moTa)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(maDonHang)
            || maDonHang.Trim().Length > 20
            || soKienThucNhan is null or < 0
            || moTa?.Length > 255)
        {
            TempData["Error"] = "Số kiện thực nhận hoặc mô tả không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }
        maDonHang = maDonHang.Trim();

        var employee = await GetCurrentEmployeeAsync();
        if (employee == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var transfer = await _context.LenhChuyenKhos.Include(l => l.DonHang).Include(l => l.SaiLechBanGiaos).FirstOrDefaultAsync(l =>
            l.MaDonHang == maDonHang
            && l.MaShipperLienKho == employee.MaNhanVien
            && l.TrangThai == WarehouseTransferState.InTransit);
        if (transfer?.SoKienXuat is null or <= 0
            || transfer.DonHang?.TrangThaiDonHang != OrderStateMachine.DangChuyenKho)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không tìm thấy lệnh đang vận chuyển của bạn.";
            return RedirectToAction(nameof(Index));
        }

        var error = WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.Handover, soKienThucNhan.Value, moTa);
        if (error != null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }
        AddAudit(employee.MaNhanVien, "Bàn giao liên kho", $"Lệnh: {transfer.MaLenhChuyen}; Bàn giao: {soKienThucNhan}; Đã nhận: {transfer.SoKienShipperNhan}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = transfer.TrangThai == WarehouseTransferState.WaitingForDestinationReceipt
                ? "Bàn giao đủ kiện; chờ kho đích nhập hàng."
                : "Đã ghi nhận sai lệch; chờ Admin xử lý.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Lệnh vừa được bàn giao bởi thao tác khác.";
        }
        return RedirectToAction(nameof(Index));
    }

    private async Task<NhanVien?> GetCurrentEmployeeAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await _context.NhanViens.FirstOrDefaultAsync(n =>
            n.UserId == userId
            && n.ChucVu == RoleNames.Shipper
            && n.TrangThaiLamViec == "Đang làm việc");
    }

    private void AddAudit(string employeeId, string action, string affectedData)
    {
        _context.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            MaNhatKy = "LOG" + Guid.NewGuid().ToString("N")[..17].ToUpperInvariant(),
            MaNhanVien = employeeId,
            HanhDong = action,
            DuLieuTacDong = affectedData,
            ThoiGian = DateTime.Now
        });
    }
}
