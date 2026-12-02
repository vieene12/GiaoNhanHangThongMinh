using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using System.Security.Claims;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.InterWarehouseShipper)]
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
                && n.ChucVu == RoleNames.InterWarehouseShipper
                && n.TrangThaiLamViec == "Đang làm việc")
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (employeeId == null) return Forbid();

        ViewBag.History = history;
        var transfers = await _context.LenhChuyenKhos
            .Include(l => l.DonHang)
            .Include(l => l.KhoNguon)
            .Include(l => l.KhoDich)
            .Include(l => l.SaiLechBanGiao)
            .Where(l => l.MaShipperLienKho == employeeId
                && (history ? !WarehouseTransferState.ActiveStates.Contains(l.TrangThai)
                    : WarehouseTransferState.ActiveStates.Contains(l.TrangThai)))
            .OrderByDescending(l => l.ThoiGianTao)
            .ToListAsync();
        return View(transfers);
    }

    [HttpPost]
    public async Task<IActionResult> AcceptTransfer(string maDonHang)
    {
        if (string.IsNullOrWhiteSpace(maDonHang) || maDonHang.Trim().Length > 20)
        {
            TempData["Error"] = "Mã đơn hàng không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }
        maDonHang = maDonHang.Trim();

        var employee = await GetCurrentEmployeeAsync();
        if (employee == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var transfer = await _context.LenhChuyenKhos.Include(l => l.DonHang).FirstOrDefaultAsync(l =>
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

        transfer.SoKienShipperNhan = transfer.SoKienXuat;
        transfer.ThoiGianNhanVanChuyen = DateTime.Now;
        transfer.TrangThai = WarehouseTransferState.InTransit;
        AddAudit(employee.MaNhanVien, "Nhận vận chuyển liên kho", $"Lệnh: {transfer.MaLenhChuyen}; Đơn: {maDonHang}");
        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Đã xác nhận nhận hàng để vận chuyển.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Lệnh vừa được nhận bởi thao tác khác.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ConfirmHandover(string maDonHang, int soKienThucNhan, string? moTa)
    {
        if (string.IsNullOrWhiteSpace(maDonHang)
            || maDonHang.Trim().Length > 20
            || soKienThucNhan < 0
            || moTa?.Length > 255)
        {
            TempData["Error"] = "Số kiện thực nhận hoặc mô tả không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }
        maDonHang = maDonHang.Trim();

        var employee = await GetCurrentEmployeeAsync();
        if (employee == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var transfer = await _context.LenhChuyenKhos.Include(l => l.DonHang).FirstOrDefaultAsync(l =>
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

        var difference = soKienThucNhan - transfer.SoKienXuat.Value;
        if (difference != 0 && string.IsNullOrWhiteSpace(moTa))
        {
            TempData["Error"] = "Phải ghi rõ mô tả khi số kiện bàn giao thiếu hoặc thừa.";
            return RedirectToAction(nameof(Index));
        }
        transfer.SoKienBanGiaoThucTe = soKienThucNhan;
        transfer.ThoiGianBanGiao = DateTime.Now;
        if (difference == 0)
        {
            transfer.TrangThai = WarehouseTransferState.WaitingForDestinationReceipt;
        }
        else
        {
            transfer.TrangThai = WarehouseTransferState.AwaitingDiscrepancyResolution;
            _context.SaiLechBanGiaos.Add(new SaiLechBanGiao
            {
                MaSaiLech = "SL" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                MaLenhChuyen = transfer.MaLenhChuyen,
                SoKienDuKien = transfer.SoKienXuat.Value,
                SoKienThucNhan = soKienThucNhan,
                ChenhLech = difference,
                LoaiSaiLech = difference < 0 ? "Thiếu" : "Thừa",
                MoTa = moTa?.Trim(),
                TrangThai = "Chờ xử lý",
                ThoiGianGhiNhan = DateTime.Now
            });
        }
        AddAudit(employee.MaNhanVien, "Bàn giao liên kho", $"Lệnh: {transfer.MaLenhChuyen}; Chênh lệch: {difference}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = difference == 0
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
            && n.ChucVu == RoleNames.InterWarehouseShipper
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
