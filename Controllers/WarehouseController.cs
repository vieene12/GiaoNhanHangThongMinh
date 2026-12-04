using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using System.Data;
using System.Security.Claims;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Admin + "," + RoleNames.WarehouseShipper)]
[ActiveOperationalEmployee]
public class WarehouseController : Controller
{
    private readonly ApplicationDbContext _context;

    public WarehouseController(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<IActionResult> Index()
    {
        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null) return Forbid();

        var stats = new
        {
            PendingOrders = await _context.DonHangs.CountAsync(d => d.TrangThaiDonHang == OrderStateMachine.MoiTao),
            InStock = await _context.TonKhos.CountAsync(t => allowedWarehouseIds.Contains(t.MaKhoHang) && t.TrangThai == "Trong kho"),
            Returns = await _context.HanhTrinhDonHangs.CountAsync(h =>
                h.TrangThai == DeliveryJourneyState.Failed
                && h.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.PendingReturn
                && _context.XuatKhos.Any(x => x.MaHanhTrinh == h.MaHanhTrinh
                    && allowedWarehouseIds.Contains(x.MaKhoHang)))
        };
        ViewBag.Stats = stats;

        ViewBag.PendingReturns = await _context.HanhTrinhDonHangs
            .Include(h => h.DonHang)
            .Where(h => h.TrangThai == DeliveryJourneyState.Failed
                && h.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.PendingReturn
                && _context.XuatKhos.Any(x => x.MaHanhTrinh == h.MaHanhTrinh
                    && allowedWarehouseIds.Contains(x.MaKhoHang)))
            .OrderBy(h => h.ThoiGianHoanThanh)
            .ToListAsync();

        var recentOrders = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Where(d => d.TrangThaiDonHang == OrderStateMachine.MoiTao
                || d.TonKhos.Any(t => allowedWarehouseIds.Contains(t.MaKhoHang))
                || d.XuatKhos.Any(x => allowedWarehouseIds.Contains(x.MaKhoHang)))
            .OrderByDescending(d => d.ThoiGianTao)
            .Take(10)
            .ToListAsync();

        return View(recentOrders);
    }

    public async Task<IActionResult> Inventory()
    {
        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null) return Forbid();

        var inventory = await _context.TonKhos
            .Include(t => t.DonHang)
            .Include(t => t.KhoHang)
            .Where(t => allowedWarehouseIds.Contains(t.MaKhoHang) && t.TrangThai == "Trong kho")
            .OrderByDescending(t => t.ThoiGianCapNhat)
            .ToListAsync();
        return View(inventory);
    }

    public async Task<IActionResult> Transfers()
    {
        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null || allowedWarehouseIds.Count == 0) return Forbid();

        var transfers = await _context.LenhChuyenKhos
            .Include(l => l.DonHang)
            .Include(l => l.KhoNguon)
            .Include(l => l.KhoDich)
            .Include(l => l.ShipperLienKho)
            .Include(l => l.SaiLechBanGiaos)
            .Where(l => allowedWarehouseIds.Contains(l.MaKhoNguon)
                || allowedWarehouseIds.Contains(l.MaKhoDich))
            .OrderByDescending(l => l.ThoiGianTao)
            .ToListAsync();
        return View(transfers);
    }

    public async Task<IActionResult> ReceiveOrder(string id)
    {
        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null || allowedWarehouseIds.Count == 0) return Forbid();

        var order = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Include(d => d.ChiTietDonHangs)
            .ThenInclude(c => c.HangHoa)
            .FirstOrDefaultAsync(d => d.MaDonHang == id && d.TrangThaiDonHang == OrderStateMachine.MoiTao);

        if (order == null) return NotFound();

        ViewBag.Warehouses = await _context.KhoHangs
            .Where(k => allowedWarehouseIds.Contains(k.MaKhoHang))
            .ToListAsync();
        return View(order);
    }

    [HttpGet]
    public async Task<IActionResult> GetOrderDetails(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return Json(new { success = false, message = "Mã đơn hàng không hợp lệ." });
        }

        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null || allowedWarehouseIds.Count == 0) return Forbid();

        var order = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Include(d => d.ChiTietDonHangs)
            .ThenInclude(c => c.HangHoa)
            .FirstOrDefaultAsync(d => d.MaDonHang == id.Trim()
                && (d.TrangThaiDonHang == OrderStateMachine.MoiTao
                    || d.TonKhos.Any(t => allowedWarehouseIds.Contains(t.MaKhoHang))
                    || d.XuatKhos.Any(x => allowedWarehouseIds.Contains(x.MaKhoHang))));

        if (order == null)
        {
            return Json(new { success = false, message = "Không tìm thấy đơn hàng trong hệ thống." });
        }

        return Json(new
        {
            success = true,
            maDonHang = order.MaDonHang,
            nguoiGui = order.KhachHang?.HoTen ?? "N/A",
            nguoiNhan = order.TenNguoiNhan,
            diaChiNhan = order.DiaChiNguoiNhan,
            tongKhoiLuong = order.TongKhoiLuong,
            trangThai = order.TrangThaiDonHang,
            items = order.ChiTietDonHangs.Select(c => new
            {
                tenHangHoa = c.HangHoa?.TenHangHoa ?? "N/A",
                soLuong = c.SoLuong,
                khoiLuong = c.HangHoa?.KhoiLuong ?? 0
            }).ToList()
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmReceipt(string maDonHang, string maKhoHang, string viTri, string ghiChu, decimal? khoiLuongThucTe, int? soLuongKienHang)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var nhanVien = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);
        if (nhanVien == null) return Forbid();

        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null || !allowedWarehouseIds.Contains(maKhoHang)) return Forbid();

        if (!khoiLuongThucTe.HasValue
            || khoiLuongThucTe <= 0
            || khoiLuongThucTe > 99_999_999.99m
            || !soLuongKienHang.HasValue
            || soLuongKienHang <= 0
            || string.IsNullOrWhiteSpace(viTri)
            || viTri.Trim().Length > 100
            || ghiChu?.Length > 255)
        {
            TempData["ErrorMessage"] = "Khối lượng, số kiện, vị trí lưu trữ hoặc ghi chú không hợp lệ.";
            return RedirectToAction(nameof(ReceiveOrder), new { id = maDonHang });
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var order = await _context.DonHangs.FirstOrDefaultAsync(d => d.MaDonHang == maDonHang);
        if (order == null) return NotFound();

        if (!OrderStateMachine.CanTransition(order.TrangThaiDonHang, OrderStateMachine.DaNhapKho))
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = $"Đơn đang ở trạng thái '{order.TrangThaiDonHang}', không thể nhập kho.";
            return RedirectToAction(nameof(Index));
        }

        var alreadyReceived = await _context.NhapKhos.AnyAsync(n => n.MaDonHang == maDonHang)
            || await _context.TonKhos.AnyAsync(t => t.MaDonHang == maDonHang && t.TrangThai == "Trong kho");
        if (alreadyReceived)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Đơn hàng đã được nhập kho trước đó.";
            return RedirectToAction(nameof(Index));
        }

        OrderStateMachine.EnsureTransition(order.TrangThaiDonHang, OrderStateMachine.DaNhapKho);
        order.TrangThaiDonHang = OrderStateMachine.DaNhapKho;

        var inventoryLog = new NhapKho
        {
            MaNhapKho = "NK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            MaDonHang = maDonHang,
            MaKhoHang = maKhoHang,
            MaNhanVien = nhanVien.MaNhanVien,
            ThoiGianNhap = DateTime.Now,
            ViTriLuuTru = viTri.Trim(),
            TrangThaiKho = "Đã nhập kho",
            TinhTrangDonHang = ghiChu?.Trim(),
            KhoiLuongThucTe = khoiLuongThucTe,
            SoLuongKienHang = soLuongKienHang
        };
        _context.NhapKhos.Add(inventoryLog);
        _context.TonKhos.Add(new TonKho
        {
            MaKhoHang = maKhoHang,
            MaDonHang = maDonHang,
            SoLuongKienHang = soLuongKienHang.Value,
            KhoiLuongThucTe = khoiLuongThucTe.Value,
            ViTriLuuTru = viTri.Trim(),
            TrangThai = "Trong kho",
            ThoiGianCapNhat = DateTime.Now
        });

        var audit = new NhatKyHeThong
        {
            MaNhatKy = "LOG" + Guid.NewGuid().ToString().Substring(0, 8).ToUpper(),
            MaNhanVien = nhanVien.MaNhanVien,
            HanhDong = "Nhập kho",
            DuLieuTacDong = $"Đơn hàng: {maDonHang}; Kho: {maKhoHang}",
            ThoiGian = DateTime.Now
        };
        _context.NhatKyHeThongs.Add(audit);

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Đơn hàng vừa được xử lý bởi người khác. Vui lòng tải lại.";
            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Đơn hàng vừa được nhập kho bởi thao tác khác hoặc dữ liệu kho không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmFailedDeliveryReturn(string maDonHang, string viTri)
    {
        if (string.IsNullOrWhiteSpace(maDonHang)
            || maDonHang.Trim().Length > 20
            || string.IsNullOrWhiteSpace(viTri)
            || viTri.Trim().Length > 100)
        {
            TempData["ErrorMessage"] = "Mã đơn hàng hoặc vị trí hoàn kho không hợp lệ.";
            return RedirectToAction(nameof(Index));
        }

        var actor = await GetCurrentEmployeeAsync();
        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (actor == null || allowedWarehouseIds == null) return Forbid();

        maDonHang = maDonHang.Trim();
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var journey = await _context.HanhTrinhDonHangs
            .Include(h => h.DonHang)
            .Where(h => h.MaDonHang == maDonHang
                && h.TrangThai == DeliveryJourneyState.Failed
                && h.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.PendingReturn)
            .OrderByDescending(h => h.ThoiGianHoanThanh)
            .FirstOrDefaultAsync();
        var export = journey == null
            ? null
            : await _context.XuatKhos.FirstOrDefaultAsync(x => x.MaHanhTrinh == journey.MaHanhTrinh);
        if (journey?.DonHang == null || export == null || !allowedWarehouseIds.Contains(export.MaKhoHang))
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Không tìm thấy đơn thất bại chờ hoàn tại kho được phân công.";
            return RedirectToAction(nameof(Index));
        }

        var stock = await _context.TonKhos.FirstOrDefaultAsync(t =>
            t.MaDonHang == maDonHang && t.MaKhoHang == export.MaKhoHang);
        if (stock == null || stock.TrangThai == "Trong kho"
            || !OrderStateMachine.CanTransition(journey.DonHang.TrangThaiDonHang, OrderStateMachine.DaNhapKho))
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Tồn kho hoặc trạng thái đơn không cho phép xác nhận hoàn kho.";
            return RedirectToAction(nameof(Index));
        }

        var now = DateTime.Now;
        stock.TrangThai = "Trong kho";
        stock.ViTriLuuTru = viTri.Trim();
        stock.ThoiGianCapNhat = now;
        journey.TrangThaiXuLyThatBai = FailedDeliveryResolutionState.Returned;
        journey.MaKhoHoan = export.MaKhoHang;
        journey.MaNguoiXuLyThatBai = actor.MaNhanVien;
        journey.ThoiGianXuLyThatBai = now;
        journey.ViTriHienTai = viTri.Trim();
        journey.DonHang.TrangThaiDonHang = OrderStateMachine.DaNhapKho;
        journey.DonHang.NgayHoanThanh = null;

        _context.NhapKhos.Add(new NhapKho
        {
            MaNhapKho = "NK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            MaDonHang = maDonHang,
            MaKhoHang = export.MaKhoHang,
            MaNhanVien = actor.MaNhanVien,
            ThoiGianNhap = now,
            ViTriLuuTru = viTri.Trim(),
            TrangThaiKho = FailedDeliveryResolutionState.Returned,
            TinhTrangDonHang = journey.LyDoThatBai,
            KhoiLuongThucTe = stock.KhoiLuongThucTe,
            SoLuongKienHang = stock.SoLuongKienHang
        });
        AddAudit(actor.MaNhanVien, "Nhập hoàn giao thất bại", $"Đơn: {maDonHang}; Kho: {export.MaKhoHang}; Hành trình: {journey.MaHanhTrinh}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["SuccessMessage"] = "Đã hoàn hàng về kho; đơn có thể được phân công giao lại trong đợt mới.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Đơn vừa được xử lý bởi thao tác khác hoặc dữ liệu tồn kho không còn phù hợp.";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmTransferExport(string maDonHang)
    {
        if (string.IsNullOrWhiteSpace(maDonHang) || maDonHang.Trim().Length > 20)
        {
            TempData["ErrorMessage"] = "Mã đơn hàng không hợp lệ.";
            return RedirectToAction(nameof(Transfers));
        }
        maDonHang = maDonHang.Trim();

        var actor = await GetCurrentEmployeeAsync();
        if (actor == null) return Forbid();
        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var transfer = await _context.LenhChuyenKhos
            .Include(l => l.DonHang)
            .FirstOrDefaultAsync(l => l.MaDonHang == maDonHang
                && l.TrangThai == WarehouseTransferState.WaitingForSourceExport);
        if (transfer == null || !allowedWarehouseIds.Contains(transfer.MaKhoNguon))
        {
            await transaction.RollbackAsync();
            return Forbid();
        }

        var stock = await _context.TonKhos.FirstOrDefaultAsync(t =>
            t.MaDonHang == maDonHang
            && t.MaKhoHang == transfer.MaKhoNguon
            && t.TrangThai == "Trong kho");
        if (stock == null
            || transfer.DonHang == null
            || !OrderStateMachine.CanTransition(
                transfer.DonHang.TrangThaiDonHang,
                OrderStateMachine.DangChuyenKho))
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Đơn không còn ở kho nguồn hoặc trạng thái không cho phép xuất chuyển kho.";
            return RedirectToAction(nameof(Transfers));
        }

        var now = DateTime.Now;
        transfer.DonHang.TrangThaiDonHang = OrderStateMachine.DangChuyenKho;
        transfer.TrangThai = WarehouseTransferState.WaitingForCarrierPickup;
        transfer.SoKienXuat = stock.SoLuongKienHang;
        transfer.ThoiGianXuatKho = now;
        transfer.MaNguoiXuatKho = actor.MaNhanVien;
        stock.TrangThai = "Đã xuất";
        stock.ThoiGianCapNhat = now;
        _context.XuatKhos.Add(new XuatKho
        {
            MaXuatKho = "XK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            MaDonHang = transfer.MaDonHang,
            MaKhoHang = transfer.MaKhoNguon,
            MaNhanVien = actor.MaNhanVien,
            MaLenhChuyen = transfer.MaLenhChuyen,
            ThoiGianXuat = now,
            SoLuongKienHang = stock.SoLuongKienHang,
            TrangThai = "Đã xuất chuyển kho"
        });
        AddAudit(actor.MaNhanVien, "Xuất kho liên kho", $"Lệnh: {transfer.MaLenhChuyen}; Đơn: {maDonHang}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["SuccessMessage"] = "Đã xác nhận xuất kho; chờ Shipper liên kho nhận hàng.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Lệnh vừa được xuất kho bởi thao tác khác.";
        }
        return RedirectToAction(nameof(Transfers));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmTransferReceipt(string maDonHang, string viTri, int? soKienThucNhan, string? moTa)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(maDonHang)
            || maDonHang.Trim().Length > 20
            || soKienThucNhan is null or < 0 || moTa?.Length > 255
            || string.IsNullOrWhiteSpace(viTri)
            || viTri.Trim().Length > 100)
        {
            TempData["ErrorMessage"] = "Mã đơn hàng, số kiện thực nhận, mô tả hoặc vị trí lưu kho đích không hợp lệ.";
            return RedirectToAction(nameof(Transfers));
        }
        maDonHang = maDonHang.Trim();

        var actor = await GetCurrentEmployeeAsync();
        if (actor == null) return Forbid();
        var allowedWarehouseIds = await GetAllowedWarehouseIdsAsync();
        if (allowedWarehouseIds == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var transfer = await _context.LenhChuyenKhos
            .Include(l => l.DonHang)
            .Include(l => l.SaiLechBanGiaos)
            .FirstOrDefaultAsync(l => l.MaDonHang == maDonHang
                && l.TrangThai == WarehouseTransferState.WaitingForDestinationReceipt);
        if (transfer == null || !allowedWarehouseIds.Contains(transfer.MaKhoDich))
        {
            await transaction.RollbackAsync();
            return Forbid();
        }

        var sourceStock = await _context.TonKhos.FirstOrDefaultAsync(t =>
            t.MaDonHang == maDonHang && t.MaKhoHang == transfer.MaKhoNguon);
        if (transfer.SoKienBanGiaoThucTe is null or <= 0
            || sourceStock == null
            || transfer.DonHang == null
            || !OrderStateMachine.CanTransition(
                transfer.DonHang.TrangThaiDonHang,
                OrderStateMachine.DaNhapKho))
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Dữ liệu bàn giao hoặc trạng thái đơn không cho phép nhập kho đích.";
            return RedirectToAction(nameof(Transfers));
        }

        var destinationStock = await _context.TonKhos.FirstOrDefaultAsync(t =>
            t.MaDonHang == maDonHang && t.MaKhoHang == transfer.MaKhoDich);
        if (destinationStock?.TrangThai == "Trong kho")
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Đơn đã tồn tại trong kho đích.";
            return RedirectToAction(nameof(Transfers));
        }

        var countError = WarehouseTransferWorkflow.ConfirmCount(transfer, TransferDiscrepancyStage.DestinationReceipt, soKienThucNhan.Value, moTa);
        if (countError != null)
        {
            TempData["ErrorMessage"] = countError;
            return RedirectToAction(nameof(Transfers));
        }
        var awaitingResolution = transfer.TrangThai == WarehouseTransferState.AwaitingDiscrepancyResolution;
        var now = DateTime.Now;
        if (!awaitingResolution)
        {
            if (destinationStock == null)
            {
                destinationStock = new TonKho
                {
                    MaKhoHang = transfer.MaKhoDich,
                    MaDonHang = transfer.MaDonHang
                };
                _context.TonKhos.Add(destinationStock);
            }
            destinationStock.SoLuongKienHang = transfer.SoKienNhapKhoThucTe!.Value;
            destinationStock.KhoiLuongThucTe = sourceStock.KhoiLuongThucTe;
            destinationStock.ViTriLuuTru = viTri.Trim();
            destinationStock.TrangThai = "Trong kho";
            destinationStock.ThoiGianCapNhat = now;

            _context.NhapKhos.Add(new NhapKho
            {
                MaNhapKho = "NK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                MaDonHang = transfer.MaDonHang,
                MaKhoHang = transfer.MaKhoDich,
                MaNhanVien = actor.MaNhanVien,
                ThoiGianNhap = now,
                ViTriLuuTru = viTri.Trim(),
                TrangThaiKho = "Đã nhập kho đích",
                TinhTrangDonHang = transfer.SaiLechBanGiaos.Count == 0 ? "Đủ kiện" : "Đã xử lý sai lệch",
                KhoiLuongThucTe = sourceStock.KhoiLuongThucTe,
                SoLuongKienHang = transfer.SoKienNhapKhoThucTe.Value
            });
            transfer.DonHang.TrangThaiDonHang = OrderStateMachine.DaNhapKho;
            transfer.TrangThai = WarehouseTransferState.Completed;
            transfer.ThoiGianNhapKhoDich = now;
            transfer.MaNguoiNhapKhoDich = actor.MaNhanVien;
        }
        AddAudit(actor.MaNhanVien, awaitingResolution ? "Kiểm đếm kho đích" : "Nhập kho đích",
            $"Lệnh: {transfer.MaLenhChuyen}; Đếm: {soKienThucNhan}; Bàn giao: {transfer.SoKienBanGiaoThucTe}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["SuccessMessage"] = awaitingResolution
                ? "Đã lưu sai lệch kiểm đếm tại kho đích; chưa nhập tồn kho. Chờ Admin xử lý rồi xác nhận nhập lại."
                : "Đã nhập kho đích theo số kiện thực nhận và hoàn thành chặng chuyển kho.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Lệnh vừa được nhập kho bởi thao tác khác.";
        }
        return RedirectToAction(nameof(Transfers));
    }

    private async Task<List<string>?> GetAllowedWarehouseIdsAsync()
    {
        if (User.IsInRole(RoleNames.Admin))
        {
            return await _context.KhoHangs.Select(k => k.MaKhoHang).ToListAsync();
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var employeeId = await _context.NhanViens
            .Where(n => n.UserId == userId)
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (employeeId == null) return null;

        var now = DateTime.Now;
        return await _context.PhanCongKhos
            .Where(p => p.MaNhanVien == employeeId
                && p.TrangThai == "Hoạt động"
                && p.NgayBatDau <= now
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
            .Select(p => p.MaKhoHang)
            .Distinct()
            .ToListAsync();
    }

    private async Task<NhanVien?> GetCurrentEmployeeAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);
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
