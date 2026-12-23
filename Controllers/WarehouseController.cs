// ============================================================================
// WarehouseController.cs — Nghiệp vụ kho hàng dành cho Admin vận hành:
// - Nhập hàng / Hoàn kho, quét mã kiểm tra đơn, Kiểm định & xác nhận phí, Trả hàng tại quầy.
// - Tồn kho, Nhập xuất liên kho, Xuất bàn giao giao khách, Kiểm đếm hoàn nhập ca & Lịch sử chứng từ.
// ============================================================================

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using System.Data;
using System.Security.Claims;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Admin)]
[ActiveOperationalEmployee]
public class WarehouseController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly DeliveryHandoverService _handoverService;
    private readonly DeliveryOperationsService _operations;

    public WarehouseController(ApplicationDbContext context, DeliveryHandoverService handoverService, DeliveryOperationsService operations)
    {
        _context = context;
        _handoverService = handoverService;
        _operations = operations;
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

        var pendingReturns = await _context.HanhTrinhDonHangs
            .Include(h => h.DonHang)
            .Where(h => h.TrangThai == DeliveryJourneyState.Failed
                && h.TrangThaiXuLyThatBai == FailedDeliveryResolutionState.PendingReturn
                && _context.XuatKhos.Any(x => x.MaHanhTrinh == h.MaHanhTrinh
                    && allowedWarehouseIds.Contains(x.MaKhoHang)))
            .OrderBy(h => h.ThoiGianHoanThanh)
            .ToListAsync();
        ViewBag.PendingReturns = pendingReturns;
        var journeyIds = pendingReturns.Select(h => h.MaHanhTrinh).ToList();
        ViewBag.ReadyReturnIds = await _context.TaskHandovers.AsNoTracking()
            .Where(b => b.Loai == TaskHandoverState.Warehouse && journeyIds.Contains(b.MaHanhTrinhNguon)
                && (b.TrangThai == TaskHandoverState.Requested || b.TrangThai == TaskHandoverState.Sent))
            .Select(b => b.MaHanhTrinhNguon).ToHashSetAsync();

        var pendingOrders = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Where(d => d.TrangThaiDonHang == OrderStateMachine.MoiTao)
            .OrderByDescending(d => d.ThoiGianTao)
            .Take(100)
            .ToListAsync();

        return View(pendingOrders);
    }

    public async Task<IActionResult> TaskReturns(string? status, string? orderId)
    {
        var query = _context.TaskHandovers.AsNoTracking().Include(b => b.HanhTrinhNguon).ThenInclude(h => h!.DonHang)
            .Where(b => b.Loai == TaskHandoverState.Warehouse);
        if (!string.IsNullOrWhiteSpace(orderId)) query = query.Where(b => b.HanhTrinhNguon!.MaDonHang == orderId.Trim());
        query = status switch
        {
            "pending" => query.Where(b => TaskHandoverState.Active.Contains(b.TrangThai)),
            "done" => query.Where(b => b.TrangThai == TaskHandoverState.Completed || b.TrangThai == TaskHandoverState.ExceptionAccepted),
            _ => query
        };
        ViewBag.Status = status;
        ViewBag.OrderId = orderId;
        return View(await query.OrderBy(b => b.TrangThai == TaskHandoverState.Completed
                || b.TrangThai == TaskHandoverState.ExceptionAccepted || b.TrangThai == TaskHandoverState.Cancelled)
            .ThenByDescending(b => b.ThoiGianTao).Take(200).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReceiveTaskReturn(string maBanGiao, int soKien, string viTri, string ghiChu, bool chapNhanSaiLech)
    {
        var actor = await GetCurrentEmployeeAsync(); if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Thông tin kiểm đếm không hợp lệ." : await _operations.ReceiveWarehouseAsync(maBanGiao, actor.MaNhanVien, soKien, viTri, ghiChu, chapNhanSaiLech);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã kiểm đếm, lập hoàn nhập và chuyển trách nhiệm về kho. Sai lệch tiếp tục tạm giữ.";
        return RedirectToAction(nameof(TaskReturns));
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

    public async Task<IActionResult> Operations(string? filter, string? code)
    {
        var query = _context.DonHangs.AsNoTracking().AsSplitQuery().Include(d => d.KhachHang).Include(d => d.TonKhos)
            .Include(d => d.HanhTrinhDonHangs).Include(d => d.XuatKhos).AsQueryable();
        if (!string.IsNullOrWhiteSpace(code)) query = query.Where(d => d.MaDonHang == code.Trim());
        query = filter switch
        {
            "held" => query.Where(d => d.TonKhos.Any(t => t.TrangThai == WarehouseRules.HoldStock)),
            "stock" => query.Where(d => d.TonKhos.Any(t => t.TrangThai == "Trong kho")),
            "fees" => query.Where(d => d.TrangThaiXacNhanPhi == WarehouseRules.AwaitingApproval),
            "handover" => query.Where(d => d.TrangThaiDonHang == OrderStateMachine.ChoShipperNhan),
            "pending" => query.Where(d => d.TrangThaiDonHang == OrderStateMachine.MoiTao),
            _ => query
        };
        var orders = await query.OrderByDescending(d => d.ThoiGianTao).Take(200).ToListAsync();
        var ids = orders.Select(d => d.MaDonHang).ToList();
        ViewBag.Transfers = await _context.LenhChuyenKhos.AsNoTracking().Where(l => ids.Contains(l.MaDonHang)).ToListAsync();
        ViewBag.Filter = filter;
        return View(orders);
    }

    public async Task<IActionResult> History(string? id, string? orderId = null)
    {
        var filterId = !string.IsNullOrWhiteSpace(orderId)
            ? orderId.Trim()
            : (string.IsNullOrWhiteSpace(id) ? null : id.Trim());
        ViewBag.FilterId = filterId;

        ViewBag.Receipts = await _context.NhapKhos.AsNoTracking()
            .Include(n => n.KhoHang)
            .Include(n => n.NhanVien)
            .Where(n => filterId == null || n.MaDonHang.Contains(filterId))
            .OrderByDescending(n => n.ThoiGianNhap)
            .Take(200)
            .ToListAsync();
        ViewBag.Exports = await _context.XuatKhos.AsNoTracking()
            .Include(x => x.KhoHang)
            .Include(x => x.NhanVien)
            .Where(x => filterId == null || x.MaDonHang.Contains(filterId))
            .OrderByDescending(x => x.ThoiGianXuat)
            .Take(200)
            .ToListAsync();
        var inspections = await _context.GoodsInspections.AsNoTracking()
            .Include(i => i.KhoHang)
            .Include(i => i.NhanVien)
            .Where(i => filterId == null || i.MaDonHang.Contains(filterId))
            .OrderByDescending(i => i.ThoiGian)
            .Take(200)
            .ToListAsync();
        return View(inspections);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmInspection(InspectionInput input, [FromServices] WarehouseInspectionService inspections)
    {
        var actor = await GetCurrentEmployeeAsync();
        if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Thông tin kiểm định chưa hợp lệ; vui lòng nhập lại." : await inspections.InspectAsync(input, actor.MaNhanVien);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã lưu kiểm định và thông báo phí trên tài khoản Customer.";
        return error == null ? RedirectToAction(nameof(Operations), new { code = input.MaDonHang })
            : RedirectToAction(nameof(ReceiveOrder), new { id = input.MaDonHang });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnAtCounter(string maDonHang, int soKien, string ghiChu, [FromServices] WarehouseInspectionService inspections)
    {
        var actor = await GetCurrentEmployeeAsync();
        if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Thông tin trả hàng không hợp lệ." : await inspections.ReturnAtCounterAsync(maDonHang, actor.MaNhanVien, soKien, ghiChu);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã lập phiếu xuất trả tại kho, giữ nguyên lịch sử.";
        return RedirectToAction(nameof(Operations));
    }

    public async Task<IActionResult> DeliveryHandover()
    {
        var journeys = await _context.HanhTrinhDonHangs.AsNoTracking()
            .Include(h => h.NhanVien).Include(h => h.DonHang).ThenInclude(o => o!.TonKhos)
            .Where(h => DeliveryJourneyState.ActiveStates.Contains(h.TrangThai))
            .OrderBy(h => h.ThoiGianTiepNhan).ToListAsync();
        var ids = journeys.Select(h => h.MaHanhTrinh).ToList();
        var sourceIds = journeys.Where(h => h.MaXuatKhoNguon != null).Select(h => h.MaXuatKhoNguon!).ToList();
        var exports = await _context.XuatKhos.AsNoTracking()
            .Where(x => (x.MaHanhTrinh != null && ids.Contains(x.MaHanhTrinh)) || sourceIds.Contains(x.MaXuatKho)).ToListAsync();
        ViewBag.Exports = journeys.Select(h => new { h.MaHanhTrinh, Export = exports.SingleOrDefault(x => x.MaHanhTrinh == h.MaHanhTrinh || x.MaXuatKho == h.MaXuatKhoNguon) })
            .Where(p => p.Export != null).ToDictionary(p => p.MaHanhTrinh, p => p.Export!);
        return View(journeys);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmDeliveryExport(string maHanhTrinh)
    {
        var actor = await GetCurrentEmployeeAsync();
        if (actor == null) return Forbid();
        var error = await _handoverService.ExportAsync(maHanhTrinh, actor.MaNhanVien);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã xác nhận xuất. Admin kho nguồn giữ hàng đến khi Shipper xác nhận nhận đủ.";
        return RedirectToAction(nameof(DeliveryHandover));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecallDeliveryExport(string maHanhTrinh, int? soKienThucNhan, string? ghiChu)
    {
        var actor = await GetCurrentEmployeeAsync();
        if (actor == null) return Forbid();
        var error = !ModelState.IsValid || soKienThucNhan == null ? "Nhập số kiện đã kiểm đếm."
            : await _handoverService.RecallAsync(maHanhTrinh, actor.MaNhanVien, soKienThucNhan.Value, ghiChu);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã nhập lại hàng chưa bàn giao; giữ nguyên phiếu xuất cũ.";
        return RedirectToAction(nameof(DeliveryHandover));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmLegacyDeliveryCount(string maHanhTrinh, int? soKienThucNhan)
    {
        var actor = await GetCurrentEmployeeAsync();
        if (actor == null) return Forbid();
        var error = !ModelState.IsValid || soKienThucNhan == null ? "Nhập số kiện đã đối chiếu thực tế."
            : await _handoverService.VerifyLegacyCountAsync(maHanhTrinh, actor.MaNhanVien, soKienThucNhan.Value);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã ghi nhận đối chiếu số kiện lịch sử; không thay đổi người xuất cũ.";
        return RedirectToAction(nameof(DeliveryHandover));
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
            .FirstOrDefaultAsync(d => d.MaDonHang == id && (d.TrangThaiDonHang == OrderStateMachine.MoiTao
                || d.TrangThaiDonHang == WarehouseRules.Held || d.TrangThaiDonHang == OrderStateMachine.DaNhapKho));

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

        if (order.PhiTamTinh != null || order.TrangThaiDonHang != OrderStateMachine.MoiTao)
        {
            TempData["ErrorMessage"] = "Đơn mới phải được kiểm định đầy đủ trước khi nhập kho.";
            return RedirectToAction(nameof(ReceiveOrder), new { id = maDonHang });
        }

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

        TempData["SuccessMessage"] = $"Đã xác nhận nhập kho đơn hàng {maDonHang} thành công.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmFailedDeliveryReturn(string maDonHang, string viTri)
    {
        await Task.CompletedTask;
        TempData["ErrorMessage"] = "Sử dụng bàn giao vận hành: Shipper xác nhận giao lại, Admin nhập số kiện thực nhận và lập hoàn nhập.";
        return RedirectToAction(nameof(TaskReturns));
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
            || !WarehouseRules.CanExport(transfer.DonHang)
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

    private async Task<List<string>?> GetAllowedWarehouseIdsAsync() =>
        await _context.KhoHangs.Select(k => k.MaKhoHang).ToListAsync();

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
