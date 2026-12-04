using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using System.Data;
using System.Security.Claims;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Admin)]
[AutoValidateAntiforgeryToken]
public class AdminController : Controller
{
    private static readonly HashSet<string> AllowedStaffRoles = new(StringComparer.Ordinal)
    {
        RoleNames.Admin, RoleNames.WarehouseShipper, RoleNames.InterWarehouseShipper
    };

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly DeliveryShiftService _deliveryShiftService;

    public AdminController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        DeliveryShiftService deliveryShiftService)
    {
        _context = context;
        _userManager = userManager;
        _deliveryShiftService = deliveryShiftService;
    }

    public async Task<IActionResult> Index()
    {
        // High-level reports
        var stats = new AdminDashboardViewModel
        {
            TotalRevenue = await _context.DonHangs
                .Where(d => d.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong)
                .SumAsync(d => d.PhiGiaoHang),
            ActiveShippers = await _context.NhanViens.CountAsync(n => n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc"),
            SuccessRate = await GetDeliverySuccessRate(),
            PendingBacklog = await _context.DonHangs.CountAsync(d => d.TrangThaiDonHang == "Đã nhập kho" || d.TrangThaiDonHang == "Mới tạo")
        };
        var recentLogs = await _context.NhatKyHeThongs
            .Include(l => l.NhanVien)
            .OrderByDescending(l => l.ThoiGian)
            .Take(10)
            .ToListAsync();

        return View(stats with { RecentLogs = recentLogs });
    }

    private async Task<double> GetDeliverySuccessRate()
    {
        var total = await _context.HanhTrinhDonHangs.CountAsync(p => p.ThoiGianHoanThanh != null
            && p.TrangThai != DeliveryJourneyState.Withdrawn);
        if (total == 0) return 0;
        var success = await _context.HanhTrinhDonHangs.CountAsync(p => p.TrangThai == "Giao hàng thành công" || p.TrangThai == "Thành công");
        return Math.Round((double)success / total * 100, 1);
    }

    // --- Staff Management ---
    public async Task<IActionResult> Staff()
    {
        var staffList = await _context.NhanViens.Include(n => n.User).ToListAsync();
        return View(staffList);
    }

    [HttpPost]
    public async Task<IActionResult> CreateStaff(string hoTen, string soDienThoai, string email, string chucVu, string password)
    {
        if (string.IsNullOrWhiteSpace(hoTen) || string.IsNullOrWhiteSpace(soDienThoai) || string.IsNullOrWhiteSpace(password))
        {
            TempData["Error"] = "Họ tên, số điện thoại và mật khẩu không được để trống.";
            return RedirectToAction(nameof(Staff));
        }

        if (!AllowedStaffRoles.Contains(chucVu))
        {
            TempData["Error"] = "Vai trò nhân viên không hợp lệ.";
            return RedirectToAction(nameof(Staff));
        }

        // Validate that this phone number is unique
        soDienThoai = soDienThoai.Trim();
        var phoneExists = await _context.NhanViens.AnyAsync(n => n.SoDienThoai == soDienThoai) || 
                            await _context.KhachHangs.AnyAsync(k => k.SoDienThoai == soDienThoai);
        if (phoneExists)
        {
            TempData["Error"] = "Số điện thoại này đã tồn tại trong hệ thống.";
            return RedirectToAction(nameof(Staff));
        }

        var dummyEmail = string.IsNullOrWhiteSpace(email) ? $"{soDienThoai}@sdms.com" : email.Trim();
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var user = new ApplicationUser
            {
                UserName = soDienThoai,
                PhoneNumber = soDienThoai,
                Email = dummyEmail,
                FullName = hoTen.Trim()
            };
            var result = await _userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = string.Join(", ", result.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Staff));
            }

            var roleResult = await _userManager.AddToRoleAsync(user, chucVu);
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = string.Join(", ", roleResult.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Staff));
            }

            _context.NhanViens.Add(new NhanVien
            {
                MaNhanVien = "NV" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                HoTen = hoTen.Trim(),
                ChucVu = chucVu,
                SoDienThoai = soDienThoai,
                Email = dummyEmail,
                UserId = user.Id,
                TrangThaiLamViec = "Đang làm việc",
                NgaySinh = DateTime.Today.AddYears(-25)
            });
            await AddAdminAuditAsync("Tạo tài khoản nhân viên", $"Nhân viên: {soDienThoai}; Vai trò: {chucVu}");
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = $"Thêm nhân viên mới thành công! Số điện thoại đăng nhập: {soDienThoai}";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không thể tạo nhân viên vì tài khoản hoặc số điện thoại đã tồn tại.";
        }

        return RedirectToAction(nameof(Staff));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleStaffStatus(string id)
    {
        var staff = await _context.NhanViens
            .Include(n => n.User)
            .FirstOrDefaultAsync(n => n.MaNhanVien == id);
        if (staff == null)
        {
            TempData["Error"] = "Không tìm thấy nhân viên.";
            return RedirectToAction(nameof(Staff));
        }

        if (staff.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier))
        {
            TempData["Error"] = "Bạn không thể tự khóa tài khoản đang đăng nhập.";
            return RedirectToAction(nameof(Staff));
        }

        if (staff.User == null)
        {
            TempData["Error"] = "Nhân viên chưa có tài khoản đăng nhập.";
            return RedirectToAction(nameof(Staff));
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var isActive = staff.TrangThaiLamViec == "Đang làm việc";
        var lockoutEnabledResult = await _userManager.SetLockoutEnabledAsync(staff.User, true);
        var lockoutEndResult = lockoutEnabledResult.Succeeded
            ? await _userManager.SetLockoutEndDateAsync(
                staff.User,
                isActive ? DateTimeOffset.UtcNow.AddYears(100) : null)
            : lockoutEnabledResult;

        if (!lockoutEnabledResult.Succeeded || !lockoutEndResult.Succeeded)
        {
            await transaction.RollbackAsync();
            var errors = lockoutEnabledResult.Errors.Concat(lockoutEndResult.Errors);
            TempData["Error"] = string.Join(", ", errors.Select(e => e.Description));
            return RedirectToAction(nameof(Staff));
        }

        staff.TrangThaiLamViec = isActive ? "Đã khóa / Nghỉ việc" : "Đang làm việc";
        await AddAdminAuditAsync(
            isActive ? "Khóa tài khoản nhân viên" : "Mở khóa tài khoản nhân viên",
            $"Nhân viên: {staff.MaNhanVien}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = isActive ? "Đã khóa tài khoản nhân viên." : "Đã mở khóa tài khoản nhân viên.";
        return RedirectToAction(nameof(Staff));
    }

    // --- Warehouse & Category Management ---
    public async Task<IActionResult> Warehouses()
    {
        var warehouses = await _context.KhoHangs.ToListAsync();
        return View(warehouses);
    }

    public async Task<IActionResult> WarehouseAssignments()
    {
        ViewBag.Warehouses = await _context.KhoHangs.OrderBy(k => k.TenKho).ToListAsync();
        ViewBag.WarehouseShippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc")
            .OrderBy(n => n.HoTen)
            .ToListAsync();

        var assignments = await _context.PhanCongKhos
            .Include(p => p.NhanVien)
            .Include(p => p.KhoHang)
            .OrderByDescending(p => p.NgayBatDau)
            .ToListAsync();
        return View(assignments);
    }

    public async Task<IActionResult> WarehouseTransfers()
    {
        var blockedOrderIds = DeliveryBatchState.OrdersInUnclosedBatches(_context.HanhTrinhDonHangs);
        ViewBag.Inventory = await _context.TonKhos
            .Include(t => t.DonHang)
            .Include(t => t.KhoHang)
            .Where(t => t.TrangThai == "Trong kho"
                && t.DonHang != null
                && t.DonHang.TrangThaiDonHang == OrderStateMachine.DaNhapKho
                && !blockedOrderIds.Contains(t.MaDonHang))
            .OrderBy(t => t.MaDonHang)
            .ToListAsync();
        ViewBag.Warehouses = await _context.KhoHangs
            .Where(k => k.TrangThai == "Hoạt động")
            .OrderBy(k => k.TenKho)
            .ToListAsync();
        ViewBag.InterWarehouseShippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.InterWarehouseShipper && n.TrangThaiLamViec == "Đang làm việc")
            .OrderBy(n => n.HoTen)
            .ToListAsync();

        var transfers = await _context.LenhChuyenKhos
            .Include(l => l.DonHang)
            .Include(l => l.KhoNguon)
            .Include(l => l.KhoDich)
            .Include(l => l.ShipperLienKho)
            .Include(l => l.SaiLechBanGiaos)
            .OrderByDescending(l => l.ThoiGianTao)
            .ToListAsync();
        return View(transfers);
    }

    [HttpPost]
    public async Task<IActionResult> CreateWarehouseTransfer(
        string maDonHang,
        string maKhoDich,
        string maShipperLienKho,
        string? ghiChu)
    {
        if (string.IsNullOrWhiteSpace(maDonHang)
            || string.IsNullOrWhiteSpace(maKhoDich)
            || string.IsNullOrWhiteSpace(maShipperLienKho)
            || ghiChu?.Length > 255)
        {
            TempData["Error"] = "Thông tin lệnh chuyển kho không hợp lệ.";
            return RedirectToAction(nameof(WarehouseTransfers));
        }

        maDonHang = maDonHang.Trim();
        maKhoDich = maKhoDich.Trim();
        maShipperLienKho = maShipperLienKho.Trim();

        var adminId = await _context.NhanViens
            .Where(n => n.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier))
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (adminId == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (await DeliveryBatchState.OrdersInUnclosedBatches(_context.HanhTrinhDonHangs)
            .AnyAsync(id => id == maDonHang))
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Đơn còn thuộc đợt giao chưa đóng. Hãy hoàn tất xử lý và đóng đợt cũ trước khi chuyển kho.";
            return RedirectToAction(nameof(WarehouseTransfers));
        }
        var stock = await _context.TonKhos
            .Include(t => t.DonHang)
            .FirstOrDefaultAsync(t => t.MaDonHang == maDonHang && t.TrangThai == "Trong kho");
        var destinationExists = await _context.KhoHangs.AnyAsync(k =>
            k.MaKhoHang == maKhoDich && k.TrangThai == "Hoạt động");
        var shipperExists = await _context.NhanViens.AnyAsync(n =>
            n.MaNhanVien == maShipperLienKho
            && n.ChucVu == RoleNames.InterWarehouseShipper
            && n.TrangThaiLamViec == "Đang làm việc");
        var activeTransferExists = await _context.LenhChuyenKhos.AnyAsync(l =>
            l.MaDonHang == maDonHang && WarehouseTransferState.ActiveStates.Contains(l.TrangThai));
        var activeDeliveryExists = await _context.HanhTrinhDonHangs.AnyAsync(h =>
            h.MaDonHang == maDonHang
            && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai));
        var previousTransfer = await _context.LenhChuyenKhos
            .Where(l => l.MaDonHang == maDonHang)
            .OrderByDescending(l => l.SoThuTuChang)
            .FirstOrDefaultAsync();

        if (stock == null
            || stock.DonHang?.TrangThaiDonHang != OrderStateMachine.DaNhapKho
            || !destinationExists
            || !shipperExists
            || stock.MaKhoHang == maKhoDich
            || activeTransferExists
            || activeDeliveryExists
            || (previousTransfer != null
                && (previousTransfer.TrangThai != WarehouseTransferState.Completed
                    || previousTransfer.MaKhoDich != stock.MaKhoHang)))
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không thể tạo lệnh: kiểm tra tồn kho, kho đích, Shipper liên kho và lệnh đang hoạt động.";
            return RedirectToAction(nameof(WarehouseTransfers));
        }

        var transfer = new LenhChuyenKho
        {
            MaLenhChuyen = "LCK" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
            MaDonHang = maDonHang,
            MaKhoNguon = stock.MaKhoHang,
            MaKhoDich = maKhoDich,
            MaShipperLienKho = maShipperLienKho,
            MaNguoiTao = adminId,
            SoThuTuChang = (previousTransfer?.SoThuTuChang ?? 0) + 1,
            MaLenhTruoc = previousTransfer?.MaLenhChuyen,
            ThoiGianTao = DateTime.Now,
            TrangThai = WarehouseTransferState.WaitingForSourceExport,
            GhiChu = ghiChu?.Trim()
        };
        OrderStateMachine.EnsureTransition(stock.DonHang!.TrangThaiDonHang, OrderStateMachine.ChoChuyenKho);
        stock.DonHang.TrangThaiDonHang = OrderStateMachine.ChoChuyenKho;
        _context.LenhChuyenKhos.Add(transfer);
        await AddAdminAuditAsync(
            "Tạo lệnh chuyển kho",
            $"Lệnh: {transfer.MaLenhChuyen}; Đơn: {maDonHang}; {stock.MaKhoHang} -> {maKhoDich}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Tạo và phân công lệnh chuyển kho thành công.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Đơn hàng vừa được tạo lệnh chuyển bởi thao tác khác.";
        }

        return RedirectToAction(nameof(WarehouseTransfers));
    }

    [HttpPost]
    public async Task<IActionResult> ResolveTransferDiscrepancy(string maLenhChuyen, string maSaiLech, string huongXuLy)
    {
        if (string.IsNullOrWhiteSpace(maLenhChuyen)
            || maLenhChuyen.Length > 20 || string.IsNullOrWhiteSpace(maSaiLech) || maSaiLech.Length > 20
            || string.IsNullOrWhiteSpace(huongXuLy)
            || huongXuLy.Trim().Length > 255)
        {
            TempData["Error"] = "Hướng xử lý sai lệch không hợp lệ.";
            return RedirectToAction(nameof(WarehouseTransfers));
        }

        var adminId = await _context.NhanViens
            .Where(n => n.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier))
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (adminId == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var transfer = await _context.LenhChuyenKhos
            .Include(l => l.SaiLechBanGiaos)
            .Include(l => l.DonHang)
            .FirstOrDefaultAsync(l => l.MaLenhChuyen == maLenhChuyen
                && l.TrangThai == WarehouseTransferState.AwaitingDiscrepancyResolution);
        var discrepancy = transfer?.SaiLechBanGiaos.SingleOrDefault(s => s.MaSaiLech == maSaiLech);
        if (transfer == null || discrepancy == null)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không tìm thấy sai lệch đang chờ xử lý.";
            return RedirectToAction(nameof(WarehouseTransfers));
        }

        var error = WarehouseTransferWorkflow.ResolveDiscrepancy(transfer, discrepancy, adminId, huongXuLy);
        if (error != null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(WarehouseTransfers));
        }
        await AddAdminAuditAsync("Xử lý sai lệch liên kho", $"Lệnh: {maLenhChuyen}; Biên bản: {maSaiLech}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = $"Đã xử lý sai lệch tại bước {discrepancy.GiaiDoan}. Trạng thái lệnh: {transfer.TrangThai}.";
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Sai lệch vừa được xử lý bởi thao tác khác.";
        }
        return RedirectToAction(nameof(WarehouseTransfers));
    }

    [HttpPost]
    public async Task<IActionResult> AssignWarehouse(string maNhanVien, string maKhoHang)
    {
        var employee = await _context.NhanViens.FirstOrDefaultAsync(n =>
            n.MaNhanVien == maNhanVien && n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc");
        var warehouseExists = await _context.KhoHangs.AnyAsync(k => k.MaKhoHang == maKhoHang);
        if (employee == null || !warehouseExists)
        {
            TempData["Error"] = "Nhân viên hoặc kho không hợp lệ.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }

        var now = DateTime.Now;
        var exists = await _context.PhanCongKhos.AnyAsync(p =>
            p.MaNhanVien == maNhanVien && p.MaKhoHang == maKhoHang
            && p.TrangThai == "Hoạt động"
            && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
        if (exists)
        {
            TempData["Error"] = "Nhân viên đã được phân công tại kho này.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        _context.PhanCongKhos.Add(new PhanCongKho
        {
            MaPhanCongKho = "PCK" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
            MaNhanVien = maNhanVien,
            MaKhoHang = maKhoHang,
            NgayBatDau = now,
            TrangThai = "Hoạt động"
        });
        await AddAdminAuditAsync("Phân công kho", $"Nhân viên: {maNhanVien}; Kho: {maKhoHang}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = "Phân công kho thành công.";
        return RedirectToAction(nameof(WarehouseAssignments));
    }

    public async Task<IActionResult> DeliveryAssignments()
    {
        var blockedOrderIds = DeliveryBatchState.OrdersInUnclosedBatches(_context.HanhTrinhDonHangs);
        ViewBag.Routes = await _context.TuyenGiaos.OrderBy(t => t.TenTuyen).ToListAsync();
        ViewBag.MissingRouteJourneys = await _context.HanhTrinhDonHangs
            .Where(h => h.MaTuyen == null && (h.TrangThai == DeliveryJourneyState.WaitingForPickup
                || h.TrangThai == DeliveryJourneyState.LegacyWaitingForPickup))
            .ToListAsync();
        var orders = await _context.DonHangs
            .Include(d => d.TonKhos.Where(t => t.TrangThai == "Trong kho"))
                .ThenInclude(t => t.KhoHang)
            .Where(d => d.TrangThaiDonHang == OrderStateMachine.DaNhapKho
                && !blockedOrderIds.Contains(d.MaDonHang))
            .OrderBy(d => d.ThoiGianTao)
            .ToListAsync();
        ViewBag.Shippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc")
            .OrderBy(n => n.HoTen)
            .ToListAsync();
        ViewBag.OpenBatches = await _context.DotGiaoHangs
            .Include(d => d.PhanCongCa)
                .ThenInclude(p => p!.NhanVien)
            .Include(d => d.PhanCongCa)
                .ThenInclude(p => p!.CaLamViec)
            .Include(d => d.HanhTrinhDonHangs)
            .Where(d => DeliveryBatchState.ActiveStates.Contains(d.TrangThai))
            .OrderBy(d => d.ThoiGianMo)
            .ToListAsync();
        return View(orders);
    }

    [HttpPost]
    public async Task<IActionResult> AssignDelivery(string maDonHang, string maNhanVien, string maTuyen)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (await DeliveryBatchState.OrdersInUnclosedBatches(_context.HanhTrinhDonHangs)
            .AnyAsync(id => id == maDonHang))
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Đơn còn thuộc đợt giao chưa đóng. Hãy hoàn tất xử lý và đóng đợt cũ trước khi phân công giao lại.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        var order = await _context.DonHangs.FirstOrDefaultAsync(d => d.MaDonHang == maDonHang);
        var shipper = await _context.NhanViens.FirstOrDefaultAsync(n =>
            n.MaNhanVien == maNhanVien && n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc");
        var stock = await _context.TonKhos.FirstOrDefaultAsync(t =>
            t.MaDonHang == maDonHang && t.TrangThai == "Trong kho");
        var now = DateTime.Now;
        var validRoute = await _context.PhanCongTuyens.AnyAsync(p =>
            p.MaNhanVien == maNhanVien && p.MaTuyen == maTuyen
            && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
        var shipperAssignedToWarehouse = stock != null && shipper != null
            && await _context.PhanCongKhos.AnyAsync(p =>
                p.MaNhanVien == shipper.MaNhanVien
                && p.MaKhoHang == stock.MaKhoHang
                && p.TrangThai == "Hoạt động"
                && p.NgayBatDau <= now
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
        var alreadyAssigned = await _context.HanhTrinhDonHangs.AnyAsync(h => h.MaDonHang == maDonHang
            && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai));
        var transferInProgress = await _context.LenhChuyenKhos.AnyAsync(l =>
            l.MaDonHang == maDonHang && WarehouseTransferState.ActiveStates.Contains(l.TrangThai));
        var shiftAssignment = shipper == null
            ? null
            : await _deliveryShiftService.FindActiveAssignmentAsync(shipper.MaNhanVien, now);
        var unfinishedPreviousShift = shiftAssignment != null && await _context.DotGiaoHangs.AnyAsync(d =>
            d.PhanCongCa!.MaNhanVien == maNhanVien
            && d.MaPhanCongCa != shiftAssignment.MaPhanCongCa
            && d.TrangThai != DeliveryBatchState.Completed);

        if (order == null || shipper == null || stock == null || !shipperAssignedToWarehouse || alreadyAssigned
            || transferInProgress || shiftAssignment == null || !validRoute || unfinishedPreviousShift
            || !OrderStateMachine.CanTransition(order.TrangThaiDonHang, OrderStateMachine.DaPhanCong))
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không thể phân công: kiểm tra trạng thái đơn, kho, tuyến được phân công và ca đang hiệu lực của Shipper.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }

        var batch = await _context.DotGiaoHangs
            .Include(d => d.HanhTrinhDonHangs)
            .FirstOrDefaultAsync(d => d.MaPhanCongCa == shiftAssignment.MaPhanCongCa
                && DeliveryBatchState.ActiveStates.Contains(d.TrangThai));
        if (batch != null && batch.TrangThai != DeliveryBatchState.Open)
        {
            TempData["Error"] = "Đợt đã bắt đầu giao, không được phân công thêm đơn.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        if (batch == null)
        {
            var previousBatch = await _context.DotGiaoHangs
                .Where(d => d.MaPhanCongCa == shiftAssignment.MaPhanCongCa)
                .OrderByDescending(d => d.SoThuTu)
                .FirstOrDefaultAsync();
            if (previousBatch != null && previousBatch.TrangThai != DeliveryBatchState.Completed)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "Đợt giao trước chưa hoàn thành nên chưa thể mở đợt mới.";
                return RedirectToAction(nameof(DeliveryAssignments));
            }

            batch = new DotGiaoHang
            {
                MaDotGiaoHang = "DGH" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
                MaPhanCongCa = shiftAssignment.MaPhanCongCa,
                SoThuTu = (previousBatch?.SoThuTu ?? 0) + 1,
                TrangThai = DeliveryBatchState.Open,
                ThoiGianMo = now
            };
            _context.DotGiaoHangs.Add(batch);
        }

        if (batch.HanhTrinhDonHangs.Any(h => h.MaDonHang == maDonHang))
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Đơn đã thuộc đợt hiện tại. Hãy hoàn tất và đóng đợt trước khi phân công giao lại.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }

        if (!DeliveryBatchState.CanAcceptOrder(batch.HanhTrinhDonHangs.Count, batch.TrangThai))
        {
            await transaction.RollbackAsync();
            TempData["Error"] = $"Đợt giao đã đủ {DeliveryBatchState.MaximumOrders} đơn. Hãy hoàn thành và đóng đợt trước khi mở đợt mới.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }

        OrderStateMachine.EnsureTransition(order.TrangThaiDonHang, OrderStateMachine.DaPhanCong);
        order.TrangThaiDonHang = OrderStateMachine.DaPhanCong;
        _context.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            MaHanhTrinh = "HT" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            MaDonHang = maDonHang,
            MaNhanVien = maNhanVien,
            MaDotGiaoHang = batch.MaDotGiaoHang,
            MaTuyen = maTuyen,
            ThoiGianTiepNhan = DateTime.Now,
            TrangThai = DeliveryJourneyState.WaitingForPickup
        });
        await AddAdminAuditAsync("Phân công giao hàng", $"Đơn: {maDonHang}; Shipper: {maNhanVien}; Đợt: {batch.MaDotGiaoHang}");

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Phân công giao hàng thành công.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Đơn hàng vừa được phân công bởi một thao tác khác.";
        }
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> AssignDeliveryRoute(string maNhanVien, string maTuyen)
    {
        var exists = await _context.TuyenGiaos.AnyAsync(t => t.MaTuyen == maTuyen);
        var employeeExists = await _context.NhanViens.AnyAsync(n => n.MaNhanVien == maNhanVien
            && n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc");
        if (!exists || !employeeExists)
        {
            TempData["Error"] = "Tuyến hoặc WarehouseShipper không hợp lệ.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        var now = DateTime.Now;
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        if (!await _context.PhanCongTuyens.AnyAsync(p => p.MaNhanVien == maNhanVien && p.MaTuyen == maTuyen
            && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now)))
        {
            _context.PhanCongTuyens.Add(new PhanCongTuyen
            {
                MaPhanCongTuyen = "PCT" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
                MaNhanVien = maNhanVien, MaTuyen = maTuyen, NgayBatDau = now
            });
            await AddAdminAuditAsync("Phân công tuyến giao", $"Shipper: {maNhanVien}; Tuyến: {maTuyen}");
            await _context.SaveChangesAsync();
        }
        await transaction.CommitAsync();
        TempData["Success"] = "Đã phân công tuyến giao.";
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> SetLegacyJourneyRoute(string maHanhTrinh, string maTuyen)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var journey = await _context.HanhTrinhDonHangs.FirstOrDefaultAsync(h => h.MaHanhTrinh == maHanhTrinh
            && h.MaTuyen == null && (h.TrangThai == DeliveryJourneyState.WaitingForPickup
                || h.TrangThai == DeliveryJourneyState.LegacyWaitingForPickup));
        var now = DateTime.Now;
        if (journey == null || !await _context.PhanCongTuyens.AnyAsync(p =>
            p.MaNhanVien == journey.MaNhanVien && p.MaTuyen == maTuyen
            && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now)))
        {
            TempData["Error"] = "Hành trình hoặc tuyến được phân công không hợp lệ.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        journey.MaTuyen = maTuyen;
        await AddAdminAuditAsync("Bổ sung tuyến hành trình cũ", $"Hành trình: {maHanhTrinh}; Tuyến: {maTuyen}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = "Đã bổ sung tuyến cho hành trình chờ nhận hàng.";
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> WithdrawExpiredBatchAssignments(string maDotGiaoHang)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var batch = await _context.DotGiaoHangs
            .Include(d => d.PhanCongCa).ThenInclude(p => p!.CaLamViec)
            .Include(d => d.HanhTrinhDonHangs).ThenInclude(h => h.DonHang).ThenInclude(o => o!.TonKhos)
            .FirstOrDefaultAsync(d => d.MaDotGiaoHang == maDotGiaoHang);
        var now = DateTime.Now;
        if (batch?.PhanCongCa == null || batch.TrangThai != DeliveryBatchState.Open
            || !DeliveryShiftService.HasEnded(batch.PhanCongCa, now))
        {
            TempData["Error"] = "Chỉ được thu hồi đơn chưa nhận của đợt đang nhận đơn khi ca đã kết thúc.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        var waiting = batch.HanhTrinhDonHangs.Where(h => DeliveryJourneyState.IsWaitingForPickup(h.TrangThai)).ToList();
        var journeyIds = waiting.Select(h => h.MaHanhTrinh).ToList();
        var exportedIds = await _context.XuatKhos.Where(x => x.MaHanhTrinh != null && journeyIds.Contains(x.MaHanhTrinh))
            .Select(x => x.MaHanhTrinh!).ToListAsync();
        if (waiting.Any(h => !DeliveryBatchState.CanWithdrawUnpicked(h, exportedIds.Contains(h.MaHanhTrinh))))
        {
            TempData["Error"] = "Không thể thu hồi: có đơn đã xuất kho hoặc trạng thái đơn/tồn kho không đồng bộ. Chưa thay đổi dữ liệu.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        foreach (var journey in waiting)
        {
            OrderStateMachine.EnsureTransition(journey.DonHang!.TrangThaiDonHang, OrderStateMachine.DaNhapKho);
            journey.DonHang.TrangThaiDonHang = OrderStateMachine.DaNhapKho;
            journey.TrangThai = DeliveryJourneyState.Withdrawn;
            journey.ThoiGianHoanThanh = now;
            await AddAdminAuditAsync("Thu hồi phân công hết ca", $"Đợt: {batch.MaDotGiaoHang}; Hành trình: {journey.MaHanhTrinh}; Đơn: {journey.MaDonHang}");
        }
        var canClose = batch.HanhTrinhDonHangs.All(h => h.TrangThai == DeliveryJourneyState.Withdrawn);
        if (canClose)
        {
            batch.TrangThai = DeliveryBatchState.Completed;
            batch.ThoiGianDong = now;
            await AddAdminAuditAsync("Đóng đợt thu hồi hết ca", $"Đợt: {batch.MaDotGiaoHang}; Số đơn thu hồi: {waiting.Count}");
        }
        else if (waiting.Count == 0)
        {
            TempData["Error"] = "Không có đơn chưa nhận để thu hồi. Đợt còn hàng đã nhận cần xử lý riêng.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = $"Đã thu hồi {waiting.Count} phân công chưa xuất kho. "
                + (canClose ? "Đợt đã đóng, đơn có thể được phân công lại." : "Đợt còn hàng đã nhận, chưa đóng đợt. Các đơn đã thu hồi có thể phân công lại.");
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Dữ liệu vừa thay đổi. Vui lòng tải lại trước khi thu hồi phân công.";
        }
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> CloseDeliveryBatch(string maDotGiaoHang)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var batch = await _context.DotGiaoHangs
            .Include(d => d.HanhTrinhDonHangs)
                .ThenInclude(h => h.DonHang)
                    .ThenInclude(o => o!.TonKhos)
            .FirstOrDefaultAsync(d => d.MaDotGiaoHang == maDotGiaoHang
                && d.TrangThai == DeliveryBatchState.Delivering);
        if (batch == null || batch.HanhTrinhDonHangs.Count == 0)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không tìm thấy đợt đang giao có đơn hàng để đóng.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }

        var journeyIds = batch.HanhTrinhDonHangs.Select(h => h.MaHanhTrinh).ToList();
        var exportedJourneyIds = (await _context.XuatKhos
            .Where(x => x.MaHanhTrinh != null && journeyIds.Contains(x.MaHanhTrinh))
            .Select(x => x.MaHanhTrinh!)
            .ToListAsync())
            .ToHashSet(StringComparer.Ordinal);
        var isConsistent = batch.HanhTrinhDonHangs.All(h =>
            (h.TrangThai == DeliveryJourneyState.Withdrawn
                ? !exportedJourneyIds.Contains(h.MaHanhTrinh)
                : exportedJourneyIds.Contains(h.MaHanhTrinh))
            && DeliveryBatchState.IsJourneyReadyToClose(h));
        if (!isConsistent)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Chưa thể đóng đợt: hành trình, trạng thái đơn và tồn kho chưa đồng bộ hoặc đơn thất bại chưa hoàn kho.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }

        batch.TrangThai = DeliveryBatchState.Completed;
        batch.ThoiGianDong = DateTime.Now;
        await AddAdminAuditAsync("Đóng đợt giao hàng", $"Đợt: {batch.MaDotGiaoHang}; Số đơn: {batch.HanhTrinhDonHangs.Count}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = "Đã đóng đợt giao hàng.";
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    private async Task AddAdminAuditAsync(string action, string affectedData)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var employeeId = await _context.NhanViens
            .Where(n => n.UserId == userId)
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (employeeId == null) throw new InvalidOperationException("Admin chưa có hồ sơ nhân viên.");

        _context.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            MaNhatKy = "LOG" + Guid.NewGuid().ToString("N")[..17].ToUpperInvariant(),
            MaNhanVien = employeeId,
            HanhDong = action,
            DuLieuTacDong = affectedData,
            ThoiGian = DateTime.Now
        });
    }

    [HttpPost]
    public async Task<IActionResult> CreateWarehouse(string maKhoHang, string tenKho, string diaChiKho, decimal dienTichKho, int sucChuaKho, string trangThai)
    {
        if (string.IsNullOrWhiteSpace(maKhoHang) || string.IsNullOrWhiteSpace(tenKho))
        {
            TempData["Error"] = "Mã kho và tên kho không được để trống.";
            return RedirectToAction(nameof(Warehouses));
        }

        var existing = await _context.KhoHangs.AnyAsync(w => w.MaKhoHang == maKhoHang);
        if (existing)
        {
            TempData["Error"] = "Mã kho hàng này đã tồn tại trong hệ thống.";
            return RedirectToAction(nameof(Warehouses));
        }

        var warehouse = new KhoHang
        {
            MaKhoHang = maKhoHang.Trim(),
            TenKho = tenKho.Trim(),
            DiaChiKho = diaChiKho?.Trim(),
            DienTichKho = dienTichKho,
            SucChuaKho = sucChuaKho,
            TrangThai = string.IsNullOrWhiteSpace(trangThai) ? "Hoạt động" : trangThai.Trim()
        };
        _context.KhoHangs.Add(warehouse);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Thêm kho hàng mới thành công!";
        return RedirectToAction(nameof(Warehouses));
    }

    public async Task<IActionResult> Categories()
    {
        var categories = await _context.NhomHangs.ToListAsync();
        return View(categories);
    }

    [HttpPost]
    public async Task<IActionResult> CreateCategory(string maNhomHang, string tenNhomHang, string moTa)
    {
        if (string.IsNullOrWhiteSpace(maNhomHang) || string.IsNullOrWhiteSpace(tenNhomHang))
        {
            TempData["Error"] = "Mã nhóm hàng và tên nhóm hàng không được để trống.";
            return RedirectToAction(nameof(Categories));
        }

        var existing = await _context.NhomHangs.AnyAsync(c => c.MaNhomHang == maNhomHang);
        if (existing)
        {
            TempData["Error"] = "Mã nhóm hàng này đã tồn tại.";
            return RedirectToAction(nameof(Categories));
        }

        var category = new NhomHang
        {
            MaNhomHang = maNhomHang.Trim(),
            TenNhomHang = tenNhomHang.Trim(),
            MoTa = moTa?.Trim()
        };
        _context.NhomHangs.Add(category);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Thêm nhóm hàng mới thành công!";
        return RedirectToAction(nameof(Categories));
    }

    // --- Delivery Routes Management ---
    public async Task<IActionResult> Routes()
    {
        var routes = await _context.TuyenGiaos.ToListAsync();
        return View(routes);
    }

    [HttpPost]
    public async Task<IActionResult> CreateRoute(string maTuyen, string tenTuyen, string khuVuc, string moTa)
    {
        if (string.IsNullOrWhiteSpace(maTuyen) || string.IsNullOrWhiteSpace(tenTuyen) || string.IsNullOrWhiteSpace(khuVuc))
        {
            TempData["Error"] = "Mã tuyến, tên tuyến và khu vực không được để trống.";
            return RedirectToAction(nameof(Routes));
        }

        var existing = await _context.TuyenGiaos.AnyAsync(r => r.MaTuyen == maTuyen);
        if (existing)
        {
            TempData["Error"] = "Mã tuyến đường này đã tồn tại trong hệ thống.";
            return RedirectToAction(nameof(Routes));
        }

        var route = new TuyenGiao
        {
            MaTuyen = maTuyen.Trim(),
            TenTuyen = tenTuyen.Trim(),
            KhuVuc = khuVuc.Trim(),
            MoTa = moTa?.Trim()
        };
        _context.TuyenGiaos.Add(route);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Thêm tuyến giao mới thành công!";
        return RedirectToAction(nameof(Routes));
    }

    // --- Work Shifts Management ---
    public async Task<IActionResult> Shifts()
    {
        var shifts = await _context.CaLamViecs.OrderBy(c => c.GioBatDau).ToListAsync();
        ViewBag.WarehouseShippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.WarehouseShipper
                && n.TrangThaiLamViec == "Đang làm việc")
            .OrderBy(n => n.HoTen)
            .ToListAsync();
        ViewBag.ShiftAssignments = await _context.PhanCongCas
            .Include(p => p.CaLamViec)
            .Include(p => p.NhanVien)
            .OrderByDescending(p => p.NgayLam)
            .ThenBy(p => p.CaLamViec!.GioBatDau)
            .ToListAsync();
        return View(shifts);
    }

    [HttpPost]
    public async Task<IActionResult> CreateShift(string maCa, string tenCa, string gioBatDau, string gioKetThuc)
    {
        if (string.IsNullOrWhiteSpace(maCa) || string.IsNullOrWhiteSpace(tenCa) || string.IsNullOrWhiteSpace(gioBatDau) || string.IsNullOrWhiteSpace(gioKetThuc))
        {
            TempData["Error"] = "Mã ca, tên ca, giờ bắt đầu và giờ kết thúc không được để trống.";
            return RedirectToAction(nameof(Shifts));
        }

        var existing = await _context.CaLamViecs.AnyAsync(s => s.MaCa == maCa);
        if (existing)
        {
            TempData["Error"] = "Mã ca làm việc này đã tồn tại trong hệ thống.";
            return RedirectToAction(nameof(Shifts));
        }

        if (!DateTime.TryParse(gioBatDau, out DateTime parsedStart) || !DateTime.TryParse(gioKetThuc, out DateTime parsedEnd))
        {
            TempData["Error"] = "Định dạng thời gian không hợp lệ.";
            return RedirectToAction(nameof(Shifts));
        }

        if (parsedStart.TimeOfDay == parsedEnd.TimeOfDay)
        {
            TempData["Error"] = "Giờ bắt đầu và kết thúc ca không được trùng nhau.";
            return RedirectToAction(nameof(Shifts));
        }

        var shift = new CaLamViec
        {
            MaCa = maCa.Trim(),
            TenCa = tenCa.Trim(),
            GioBatDau = parsedStart,
            GioKetThuc = parsedEnd
        };
        _context.CaLamViecs.Add(shift);
        await _context.SaveChangesAsync();
        TempData["Success"] = "Thêm ca làm việc mới thành công!";
        return RedirectToAction(nameof(Shifts));
    }

    [HttpPost]
    public async Task<IActionResult> AssignShift(string maCa, string maNhanVien, DateTime ngayLam)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var workDate = ngayLam.Date;
        var shift = await _context.CaLamViecs.FirstOrDefaultAsync(c => c.MaCa == maCa);
        // Serialize assignments for one Shipper, including when no previous assignment exists.
        var shipper = await _context.NhanViens
            .FromSqlInterpolated($"SELECT * FROM [NhanVien] WITH (UPDLOCK, HOLDLOCK) WHERE [MaNhanVien] = {maNhanVien}")
            .FirstOrDefaultAsync(n =>
                n.MaNhanVien == maNhanVien
                && n.ChucVu == RoleNames.WarehouseShipper
                && n.TrangThaiLamViec == "Đang làm việc");
        if (shift == null || shipper == null || workDate == default)
        {
            TempData["Error"] = "Ca làm việc hoặc WarehouseShipper không hợp lệ.";
            return RedirectToAction(nameof(Shifts));
        }

        var nearbyAssignments = await _context.PhanCongCas
            .Include(p => p.CaLamViec)
            .Where(p => p.MaNhanVien == maNhanVien
                && p.NgayLam >= workDate.AddDays(-1)
                && p.NgayLam <= workDate.AddDays(1))
            .ToListAsync();
        if (nearbyAssignments.Any(p => p.CaLamViec != null
            && DeliveryShiftService.Overlaps(shift, workDate, p.CaLamViec, p.NgayLam)))
        {
            TempData["Error"] = "WarehouseShipper đã có ca làm việc trùng thời gian.";
            return RedirectToAction(nameof(Shifts));
        }

        _context.PhanCongCas.Add(new PhanCongCa
        {
            MaPhanCongCa = "PCC" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
            MaCa = shift.MaCa,
            MaNhanVien = shipper.MaNhanVien,
            NgayLam = workDate,
            TrangThai = ShiftAssignmentState.Scheduled
        });
        await AddAdminAuditAsync("Phân công ca", $"Shipper: {shipper.MaNhanVien}; Ca: {shift.MaCa}; Ngày: {workDate:yyyy-MM-dd}");
        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Phân công ca thành công.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Phân công ca đã tồn tại hoặc vừa được tạo bởi thao tác khác.";
        }
        return RedirectToAction(nameof(Shifts));
    }

    // --- Audit Logs ---
    public async Task<IActionResult> AuditLogs()
    {
        var logs = await _context.NhatKyHeThongs
            .Include(l => l.NhanVien)
            .OrderByDescending(l => l.ThoiGian)
            .ToListAsync();
        return View(logs);
    }

    // --- Order Statistics Report ---
    public async Task<IActionResult> OrderReport()
    {
        // Thống kê theo trạng thái
        var byStatus = await _context.DonHangs
            .GroupBy(d => d.TrangThaiDonHang)
            .Select(g => new { TrangThai = g.Key, SoLuong = g.Count(), TongPhi = g.Sum(d => d.PhiGiaoHang) })
            .OrderByDescending(g => g.SoLuong)
            .ToListAsync();

        // Thống kê theo tháng (12 tháng gần nhất)
        var twelveMonthsAgo = DateTime.Now.AddMonths(-11);
        var byMonth = await _context.DonHangs
            .Where(d => d.ThoiGianTao >= twelveMonthsAgo)
            .GroupBy(d => new { d.ThoiGianTao.Year, d.ThoiGianTao.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, SoLuong = g.Count(), TongPhi = g.Sum(d => d.PhiGiaoHang) })
            .OrderBy(g => g.Year).ThenBy(g => g.Month)
            .ToListAsync();

        // Thống kê theo shipper (top 10)
        var byShipper = await _context.HanhTrinhDonHangs
            .Include(h => h.NhanVien)
            .GroupBy(h => h.MaNhanVien)
            .Select(g => new
            {
                MaNhanVien = g.Key,
                TenNhanVien = g.First().NhanVien != null ? g.First().NhanVien!.HoTen : "N/A",
                TongDon = g.Count(),
                ThanhCong = g.Count(h => h.TrangThai == DeliveryJourneyState.Succeeded),
                ThatBai = g.Count(h => h.TrangThai == DeliveryJourneyState.Failed)
            })
            .OrderByDescending(g => g.TongDon)
            .Take(10)
            .ToListAsync();

        // Tổng hợp chung
        var tongDonHang = await _context.DonHangs.CountAsync();
        var tongDoanhThu = await _context.DonHangs
            .Where(d => d.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong)
            .SumAsync(d => d.PhiGiaoHang);
        var tongPhiGiao = await _context.DonHangs.SumAsync(d => d.PhiGiaoHang);
        var donThanhCong = await _context.HanhTrinhDonHangs.CountAsync(h => h.TrangThai == DeliveryJourneyState.Succeeded);
        var donThatBai = await _context.HanhTrinhDonHangs.CountAsync(h => h.TrangThai == DeliveryJourneyState.Failed);
        var codPayments = await _context.ThanhToans
            .Include(t => t.DonHang)
            .Include(t => t.NguoiNhanNop)
            .Include(t => t.NguoiDoiSoat)
            .Where(t => t.PhuongThucThanhToan == "COD" || t.PhuongThucThanhToan == "Tiền mặt (COD)")
            .OrderByDescending(t => t.ThoiGianThanhToan)
            .ToListAsync();

        ViewBag.ByStatus = byStatus.Select(x => new { x.TrangThai, x.SoLuong, x.TongPhi }).ToList<dynamic>();
        ViewBag.ByMonth = byMonth.Select(x => new { x.Year, x.Month, x.SoLuong, x.TongPhi }).ToList<dynamic>();
        ViewBag.ByShipper = byShipper.Select(x => new { x.TenNhanVien, x.TongDon, x.ThanhCong, x.ThatBai }).ToList<dynamic>();
        ViewBag.TongDonHang = tongDonHang;
        ViewBag.TongDoanhThu = tongDoanhThu;
        ViewBag.TongPhiGiao = tongPhiGiao;
        ViewBag.TongCodDaThu = codPayments
            .Where(t => CodPaymentState.HasConfirmedCollection(t.TrangThaiThanhToan))
            .Sum(t => t.SoTienThanhToan);
        ViewBag.SoKhoanCodCanKiemTra = codPayments.Count(t => !CodPaymentState.HasConfirmedCollection(t.TrangThaiThanhToan));
        ViewBag.TongCodChoNop = codPayments
            .Where(t => t.TrangThaiThanhToan == CodPaymentState.Collected)
            .Sum(t => t.SoTienThanhToan);
        ViewBag.TongCodDaNop = codPayments
            .Where(t => t.TrangThaiThanhToan == CodPaymentState.Submitted)
            .Sum(t => t.SoTienThanhToan);
        ViewBag.TongCodDaDoiSoat = codPayments
            .Where(t => t.TrangThaiThanhToan == CodPaymentState.Reconciled)
            .Sum(t => t.SoTienThanhToan);
        ViewBag.CodPayments = codPayments;
        ViewBag.DonThanhCong = donThanhCong;
        ViewBag.DonThatBai = donThatBai;
        ViewBag.NgayXuatBaoCao = DateTime.Now;

        return View();
    }

    [HttpPost]
    public async Task<IActionResult> ConfirmCodRemittance(string maThanhToan)
    {
        return await AdvanceCodPaymentAsync(
            maThanhToan,
            CodPaymentState.Collected,
            CodPaymentState.Submitted,
            "Xác nhận Shipper nộp COD");
    }

    [HttpPost]
    public async Task<IActionResult> ReconcileCod(string maThanhToan)
    {
        return await AdvanceCodPaymentAsync(
            maThanhToan,
            CodPaymentState.Submitted,
            CodPaymentState.Reconciled,
            "Đối soát COD");
    }

    private async Task<IActionResult> AdvanceCodPaymentAsync(
        string maThanhToan,
        string expectedState,
        string nextState,
        string auditAction)
    {
        var adminId = await _context.NhanViens
            .Where(n => n.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier))
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (adminId == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var payment = await _context.ThanhToans.FirstOrDefaultAsync(t =>
            t.MaThanhToan == maThanhToan
            && (t.PhuongThucThanhToan == "COD" || t.PhuongThucThanhToan == "Tiền mặt (COD)"));
        if (payment == null
            || payment.TrangThaiThanhToan != expectedState
            || !CodPaymentState.CanTransition(payment.TrangThaiThanhToan, nextState))
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Khoản COD không tồn tại hoặc không còn ở trạng thái phù hợp.";
            return RedirectToAction(nameof(OrderReport));
        }

        var now = DateTime.Now;
        payment.TrangThaiThanhToan = nextState;
        if (nextState == CodPaymentState.Submitted)
        {
            payment.MaNguoiNhanNop = adminId;
            payment.ThoiGianNop = now;
        }
        else
        {
            payment.MaNguoiDoiSoat = adminId;
            payment.ThoiGianDoiSoat = now;
        }
        await AddAdminAuditAsync(auditAction, $"Thanh toán: {payment.MaThanhToan}; Đơn: {payment.MaDonHang}; Số tiền: {payment.SoTienThanhToan:0}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = $"Đã chuyển khoản COD sang trạng thái '{nextState}'.";
        return RedirectToAction(nameof(OrderReport));
    }

    [HttpPost]
    public async Task<IActionResult> EditStaff(string maNhanVien, string hoTen, string soDienThoai, string email, string chucVu, string password)
    {
        var staff = await _context.NhanViens.Include(n => n.User).FirstOrDefaultAsync(n => n.MaNhanVien == maNhanVien);
        if (staff == null)
        {
            TempData["Error"] = "Không tìm thấy nhân viên.";
            return RedirectToAction(nameof(Staff));
        }

        if (string.IsNullOrWhiteSpace(hoTen) || string.IsNullOrWhiteSpace(soDienThoai))
        {
            TempData["Error"] = "Họ tên và số điện thoại không được để trống.";
            return RedirectToAction(nameof(Staff));
        }

        if (!AllowedStaffRoles.Contains(chucVu))
        {
            TempData["Error"] = "Vai trò nhân viên không hợp lệ.";
            return RedirectToAction(nameof(Staff));
        }

        soDienThoai = soDienThoai.Trim();
        if (staff.SoDienThoai != soDienThoai)
        {
            var phoneExists = await _context.NhanViens.AnyAsync(n => n.SoDienThoai == soDienThoai) || 
                                await _context.KhachHangs.AnyAsync(k => k.SoDienThoai == soDienThoai);
            if (phoneExists)
            {
                TempData["Error"] = "Số điện thoại này đã tồn tại.";
                return RedirectToAction(nameof(Staff));
            }
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            staff.HoTen = hoTen.Trim();
            staff.SoDienThoai = soDienThoai;
            staff.Email = email?.Trim();

            if (staff.User != null)
            {
                staff.User.FullName = staff.HoTen;
                staff.User.PhoneNumber = soDienThoai;
                staff.User.Email = staff.Email;
                staff.User.UserName = soDienThoai;

                var updateResult = await _userManager.UpdateAsync(staff.User);
                if (!updateResult.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = string.Join(", ", updateResult.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Staff));
                }

                if (staff.ChucVu != chucVu)
                {
                    var removeRoleResult = await _userManager.RemoveFromRoleAsync(staff.User, staff.ChucVu);
                    if (!removeRoleResult.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        TempData["Error"] = string.Join(", ", removeRoleResult.Errors.Select(e => e.Description));
                        return RedirectToAction(nameof(Staff));
                    }

                    var addRoleResult = await _userManager.AddToRoleAsync(staff.User, chucVu);
                    if (!addRoleResult.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        TempData["Error"] = string.Join(", ", addRoleResult.Errors.Select(e => e.Description));
                        return RedirectToAction(nameof(Staff));
                    }
                }

                if (!string.IsNullOrWhiteSpace(password))
                {
                    var token = await _userManager.GeneratePasswordResetTokenAsync(staff.User);
                    var passwordResult = await _userManager.ResetPasswordAsync(staff.User, token, password);
                    if (!passwordResult.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        TempData["Error"] = "Không thể cập nhật mật khẩu: "
                            + string.Join(", ", passwordResult.Errors.Select(e => e.Description));
                        return RedirectToAction(nameof(Staff));
                    }
                }
            }

            staff.ChucVu = chucVu;
            await AddAdminAuditAsync("Cập nhật nhân viên", $"Nhân viên: {staff.MaNhanVien}; Vai trò: {chucVu}");
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Cập nhật nhân viên thành công!";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không thể cập nhật nhân viên vì tài khoản hoặc số điện thoại bị trùng.";
        }
        return RedirectToAction(nameof(Staff));
    }

    [HttpPost]
    public async Task<IActionResult> EditWarehouse(string maKhoHang, string tenKho, string diaChiKho, decimal dienTichKho, int sucChuaKho, string trangThai)
    {
        var warehouse = await _context.KhoHangs.FindAsync(maKhoHang);
        if (warehouse == null)
        {
            TempData["Error"] = "Không tìm thấy kho hàng.";
            return RedirectToAction(nameof(Warehouses));
        }

        if (string.IsNullOrWhiteSpace(tenKho))
        {
            TempData["Error"] = "Tên kho không được để trống.";
            return RedirectToAction(nameof(Warehouses));
        }

        warehouse.TenKho = tenKho.Trim();
        warehouse.DiaChiKho = diaChiKho?.Trim();
        warehouse.DienTichKho = dienTichKho;
        warehouse.SucChuaKho = sucChuaKho;
        warehouse.TrangThai = string.IsNullOrWhiteSpace(trangThai) ? "Hoạt động" : trangThai.Trim();

        await _context.SaveChangesAsync();
        TempData["Success"] = "Cập nhật kho hàng thành công!";
        return RedirectToAction(nameof(Warehouses));
    }

    [HttpPost]
    public async Task<IActionResult> EditCategory(string maNhomHang, string tenNhomHang, string moTa)
    {
        var category = await _context.NhomHangs.FindAsync(maNhomHang);
        if (category == null)
        {
            TempData["Error"] = "Không tìm thấy nhóm hàng.";
            return RedirectToAction(nameof(Categories));
        }

        if (string.IsNullOrWhiteSpace(tenNhomHang))
        {
            TempData["Error"] = "Tên nhóm hàng không được để trống.";
            return RedirectToAction(nameof(Categories));
        }

        category.TenNhomHang = tenNhomHang.Trim();
        category.MoTa = moTa?.Trim();

        await _context.SaveChangesAsync();
        TempData["Success"] = "Cập nhật nhóm hàng thành công!";
        return RedirectToAction(nameof(Categories));
    }

    [HttpPost]
    public async Task<IActionResult> EditRoute(string maTuyen, string tenTuyen, string khuVuc, string moTa)
    {
        var route = await _context.TuyenGiaos.FindAsync(maTuyen);
        if (route == null)
        {
            TempData["Error"] = "Không tìm thấy tuyến đường.";
            return RedirectToAction(nameof(Routes));
        }

        if (string.IsNullOrWhiteSpace(tenTuyen) || string.IsNullOrWhiteSpace(khuVuc))
        {
            TempData["Error"] = "Tên tuyến và khu vực không được để trống.";
            return RedirectToAction(nameof(Routes));
        }

        route.TenTuyen = tenTuyen.Trim();
        route.KhuVuc = khuVuc.Trim();
        route.MoTa = moTa?.Trim();

        await _context.SaveChangesAsync();
        TempData["Success"] = "Cập nhật tuyến đường thành công!";
        return RedirectToAction(nameof(Routes));
    }

    // --- Customer Management ---
    public async Task<IActionResult> Customers(string search)
    {
        var query = _context.KhachHangs
            .Include(k => k.User)
            .Include(k => k.DonHangs)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim().ToLower();
            query = query.Where(k => k.HoTen.ToLower().Contains(search) || 
                                     k.SoDienThoai.Contains(search) || 
                                     (k.Email != null && k.Email.ToLower().Contains(search)));
        }

        var customers = await query.ToListAsync();
        ViewBag.Search = search;
        return View(customers);
    }

    [HttpGet]
    public async Task<IActionResult> GetCustomerDetails(string id)
    {
        var customer = await _context.KhachHangs
            .Include(k => k.User)
            .Include(k => k.DonHangs)
            .FirstOrDefaultAsync(k => k.MaKhachHang == id);

        if (customer == null)
        {
            return NotFound();
        }

        var isLocked = false;
        if (customer.User != null)
        {
            isLocked = await _userManager.IsLockedOutAsync(customer.User);
        }

        var orders = customer.DonHangs
            .OrderByDescending(d => d.ThoiGianTao)
            .Select(d => new
            {
                maDonHang = d.MaDonHang,
                thoiGianTao = d.ThoiGianTao.ToString("dd/MM/yyyy HH:mm"),
                ngayGiaoDuKien = d.NgayGiaoDuKien.HasValue ? d.NgayGiaoDuKien.Value.ToString("dd/MM/yyyy") : "Chưa xác định",
                tongKhoiLuong = d.TongKhoiLuong,
                phiGiaoHang = d.PhiGiaoHang.ToString("N0") + " đ",
                trangThaiDonHang = d.TrangThaiDonHang
            })
            .ToList();

        return Json(new
        {
            maKhachHang = customer.MaKhachHang,
            hoTen = customer.HoTen,
            soDienThoai = customer.SoDienThoai,
            email = customer.Email ?? "",
            diaChi = customer.DiaChi ?? "",
            isLocked = isLocked,
            hasUser = customer.UserId != null,
            orders = orders
        });
    }

    [HttpPost]
    public async Task<IActionResult> EditCustomer(string maKhachHang, string hoTen, string soDienThoai, string email, string diaChi)
    {
        var customer = await _context.KhachHangs.Include(k => k.User).FirstOrDefaultAsync(k => k.MaKhachHang == maKhachHang);
        if (customer == null)
        {
            TempData["Error"] = "Không tìm thấy khách hàng.";
            return RedirectToAction(nameof(Customers));
        }

        if (string.IsNullOrWhiteSpace(hoTen) || string.IsNullOrWhiteSpace(soDienThoai))
        {
            TempData["Error"] = "Họ tên và số điện thoại không được để trống.";
            return RedirectToAction(nameof(Customers));
        }

        // Validate phone number unique among NhanVien and other KhachHang
        if (customer.SoDienThoai != soDienThoai)
        {
            var phoneExists = await _context.NhanViens.AnyAsync(n => n.SoDienThoai == soDienThoai) || 
                                await _context.KhachHangs.AnyAsync(k => k.SoDienThoai == soDienThoai && k.MaKhachHang != maKhachHang);
            if (phoneExists)
            {
                TempData["Error"] = "Số điện thoại này đã được sử dụng bởi người dùng khác.";
                return RedirectToAction(nameof(Customers));
            }
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            customer.HoTen = hoTen.Trim();
            customer.SoDienThoai = soDienThoai.Trim();
            customer.Email = email?.Trim();
            customer.DiaChi = diaChi?.Trim();

            if (customer.User != null)
            {
                customer.User.FullName = customer.HoTen;
                customer.User.PhoneNumber = customer.SoDienThoai;
                customer.User.Address = customer.DiaChi;
                customer.User.Email = customer.Email;
                customer.User.UserName = customer.SoDienThoai;

                var result = await _userManager.UpdateAsync(customer.User);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "Lỗi khi cập nhật tài khoản người dùng: " + string.Join(", ", result.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Customers));
                }
            }

            await AddAdminAuditAsync("Cập nhật khách hàng", $"Khách hàng: {customer.MaKhachHang}");
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = "Cập nhật thông tin khách hàng thành công!";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không thể cập nhật khách hàng vì tài khoản hoặc số điện thoại bị trùng.";
        }
        return RedirectToAction(nameof(Customers));
    }

    [HttpPost]
    public async Task<IActionResult> ToggleCustomerStatus(string id)
    {
        var customer = await _context.KhachHangs.Include(k => k.User).FirstOrDefaultAsync(k => k.MaKhachHang == id);
        if (customer == null)
        {
            TempData["Error"] = "Không tìm thấy khách hàng.";
            return RedirectToAction(nameof(Customers));
        }

        if (customer.User == null)
        {
            TempData["Error"] = "Khách hàng này không có tài khoản đăng nhập để khóa.";
            return RedirectToAction(nameof(Customers));
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var isLocked = await _userManager.IsLockedOutAsync(customer.User);
        var lockoutEnabledResult = await _userManager.SetLockoutEnabledAsync(customer.User, true);
        var lockoutEndResult = lockoutEnabledResult.Succeeded
            ? await _userManager.SetLockoutEndDateAsync(
                customer.User,
                isLocked ? null : DateTimeOffset.UtcNow.AddYears(100))
            : lockoutEnabledResult;

        if (!lockoutEnabledResult.Succeeded || !lockoutEndResult.Succeeded)
        {
            await transaction.RollbackAsync();
            var errors = lockoutEnabledResult.Errors.Concat(lockoutEndResult.Errors);
            TempData["Error"] = string.Join(", ", errors.Select(e => e.Description));
            return RedirectToAction(nameof(Customers));
        }

        await AddAdminAuditAsync(
            isLocked ? "Mở khóa tài khoản khách hàng" : "Khóa tài khoản khách hàng",
            $"Khách hàng: {customer.MaKhachHang}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = isLocked
            ? $"Đã mở khóa tài khoản khách hàng {customer.HoTen} thành công!"
            : $"Đã khóa tài khoản khách hàng {customer.HoTen} thành công!";

        return RedirectToAction(nameof(Customers));
    }

    [HttpPost]
    public async Task<IActionResult> CreateCustomer(string hoTen, string soDienThoai, string email, string diaChi, string password)
    {
        if (string.IsNullOrWhiteSpace(hoTen) || string.IsNullOrWhiteSpace(soDienThoai) || string.IsNullOrWhiteSpace(password))
        {
            TempData["Error"] = "Họ tên, số điện thoại và mật khẩu không được để trống.";
            return RedirectToAction(nameof(Customers));
        }

        // Validate phone number unique among NhanVien and KhachHang
        soDienThoai = soDienThoai.Trim();
        var phoneExists = await _context.NhanViens.AnyAsync(n => n.SoDienThoai == soDienThoai) || 
                            await _context.KhachHangs.AnyAsync(k => k.SoDienThoai == soDienThoai);
        if (phoneExists)
        {
            TempData["Error"] = "Số điện thoại này đã tồn tại trong hệ thống.";
            return RedirectToAction(nameof(Customers));
        }

        var dummyEmail = string.IsNullOrWhiteSpace(email) ? $"{soDienThoai}@sdms.com" : email.Trim();
        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            var user = new ApplicationUser
            {
                UserName = soDienThoai,
                PhoneNumber = soDienThoai,
                Email = dummyEmail,
                FullName = hoTen.Trim(),
                Address = diaChi?.Trim()
            };
            var result = await _userManager.CreateAsync(user, password);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = "Lỗi tạo tài khoản: " + string.Join(", ", result.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Customers));
            }

            var roleResult = await _userManager.AddToRoleAsync(user, "Customer");
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync();
                TempData["Error"] = string.Join(", ", roleResult.Errors.Select(e => e.Description));
                return RedirectToAction(nameof(Customers));
            }

            _context.KhachHangs.Add(new KhachHang
            {
                MaKhachHang = "KH" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                HoTen = hoTen.Trim(),
                SoDienThoai = soDienThoai,
                Email = dummyEmail,
                DiaChi = diaChi?.Trim(),
                UserId = user.Id
            });
            await AddAdminAuditAsync("Tạo tài khoản khách hàng", $"Khách hàng: {soDienThoai}");
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = $"Thêm khách hàng mới thành công! Số điện thoại đăng nhập: {soDienThoai}";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không thể tạo khách hàng vì tài khoản hoặc số điện thoại đã tồn tại.";
        }

        return RedirectToAction(nameof(Customers));
    }

    [HttpPost]
    public async Task<IActionResult> DeleteCustomer(string id)
    {
        var customer = await _context.KhachHangs.Include(k => k.User).FirstOrDefaultAsync(k => k.MaKhachHang == id);
        if (customer == null)
        {
            TempData["Error"] = "Không tìm thấy khách hàng.";
            return RedirectToAction(nameof(Customers));
        }

        // Check if customer has any orders
        var hasOrders = await _context.DonHangs.AnyAsync(d => d.MaKhachHang == id);
        if (hasOrders)
        {
            TempData["Error"] = "Không thể xóa khách hàng vì đã có lịch sử đơn hàng trên hệ thống. Hãy sử dụng chức năng Khóa tài khoản để đảm bảo an toàn dữ liệu.";
            return RedirectToAction(nameof(Customers));
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        try
        {
            _context.KhachHangs.Remove(customer);

            if (customer.User != null)
            {
                var result = await _userManager.DeleteAsync(customer.User);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "Lỗi khi xóa tài khoản người dùng: " + string.Join(", ", result.Errors.Select(e => e.Description));
                    return RedirectToAction(nameof(Customers));
                }
            }

            await AddAdminAuditAsync("Xóa khách hàng", $"Khách hàng: {customer.MaKhachHang}");
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["Success"] = $"Đã xóa khách hàng {customer.HoTen} thành công!";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Không thể xóa khách hàng vì dữ liệu đang được tham chiếu.";
        }
        return RedirectToAction(nameof(Customers));
    }
}
