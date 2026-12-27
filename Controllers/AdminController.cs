// ============================================================================
// AdminController.cs — Trung tâm quản trị & điều phối của Admin:
// - Tổng quan Dashboard, Báo cáo thống kê, Nhật ký hệ thống.
// - Quản lý danh mục: Nhân sự, Khách hàng, Kho bãi, Nhóm hàng, Tuyến đường (gắn Kho), Ca làm việc.
// - Điều phối vận hành: Phân công kho (1 Shipper = 1 kho hoạt động, hỗ trợ Chuyển kho/Kết thúc),
//   Phân công giao hàng (lọc tuyến theo kho của Shipper), Điều chuyển liên kho & Chốt ca.
// ============================================================================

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
[ActiveOperationalEmployee]
[AutoValidateAntiforgeryToken]
public class AdminController : Controller
{
    private static readonly HashSet<string> AllowedStaffRoles = new(StringComparer.Ordinal)
    {
        RoleNames.Admin, RoleNames.Shipper
    };

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly DeliveryShiftService _deliveryShiftService;
    private readonly DeliveryOperationsService _operations;

    public AdminController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        DeliveryShiftService deliveryShiftService,
        DeliveryOperationsService operations)
    {
        _context = context;
        _userManager = userManager;
        _deliveryShiftService = deliveryShiftService;
        _operations = operations;
    }

    public async Task<IActionResult> Index()
    {
        var totalRevenue = await _context.DonHangs
            .Where(d => d.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong)
            .SumAsync(d => d.PhiGiaoHang);
        var activeShippers = await _context.NhanViens
            .CountAsync(n => n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc");
        var successRate = await GetDeliverySuccessRate();

        // Action queue counts
        var statusCounts = await _context.DonHangs.AsNoTracking()
            .GroupBy(d => d.TrangThaiDonHang)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync();
        int CountOf(params string[] states) => statusCounts.Where(s => states.Contains(s.Status)).Sum(s => s.Count);

        var totalOrders = statusCounts.Sum(s => s.Count);
        var pendingInspection = CountOf(OrderStateMachine.MoiTao, WarehouseRules.Held);
        var pendingDispatch = CountOf(OrderStateMachine.DaNhapKho);
        var pendingBacklog = CountOf(OrderStateMachine.MoiTao, OrderStateMachine.DaNhapKho);
        var pendingCodConfirm = await _context.CodDocuments.AsNoTracking()
            .CountAsync(d => d.Kind == "Remittance" && d.Status == "Pending");
        var pendingTransferIssues = await _context.LenhChuyenKhos.AsNoTracking()
            .CountAsync(l => l.TrangThai == WarehouseTransferState.AwaitingDiscrepancyResolution);

        // 14-day order volume trend (anchor to latest order date if no orders in last 14 calendar days)
        var today = DateTime.Today;
        var latestOrderDate = await _context.DonHangs.AsNoTracking()
            .OrderByDescending(d => d.ThoiGianTao)
            .Select(d => (DateTime?)d.ThoiGianTao)
            .FirstOrDefaultAsync();
        var anchorEnd = (latestOrderDate.HasValue && latestOrderDate.Value.Date < today.AddDays(-13))
            ? latestOrderDate.Value.Date
            : today;
        var windowStart = anchorEnd.AddDays(-13);
        var windowEndExclusive = anchorEnd.AddDays(1);

        var dailyRaw = await _context.DonHangs.AsNoTracking()
            .Where(d => d.ThoiGianTao >= windowStart && d.ThoiGianTao < windowEndExclusive)
            .GroupBy(d => d.ThoiGianTao.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Day, x => x.Count);

        var dailyTrend = Enumerable.Range(0, 14)
            .Select(offset =>
            {
                var day = windowStart.AddDays(offset);
                return new DashboardDailyPoint(day.ToString("dd/MM"), dailyRaw.GetValueOrDefault(day, 0));
            })
            .ToList();

        // 4 semantic status groups for Doughnut chart (shared with OrderReport)
        var statusGroups = BuildStatusGroups(statusCounts.Select(s => (s.Status, s.Count)));

        var recentLogs = await _context.NhatKyHeThongs
            .Include(l => l.NhanVien)
            .OrderByDescending(l => l.ThoiGian)
            .Take(8)
            .ToListAsync();

        var stats = new AdminDashboardViewModel
        {
            TotalRevenue = totalRevenue,
            ActiveShippers = activeShippers,
            SuccessRate = successRate,
            PendingBacklog = pendingBacklog,
            TotalOrders = totalOrders,
            PendingInspectionCount = pendingInspection,
            PendingDispatchCount = pendingDispatch,
            PendingCodConfirmCount = pendingCodConfirm,
            PendingTransferIssueCount = pendingTransferIssues,
            TrendRangeLabel = $"{windowStart:dd/MM} – {anchorEnd:dd/MM/yyyy}",
            DailyTrend = dailyTrend,
            StatusGroups = statusGroups,
            RecentLogs = recentLogs
        };

        return View(stats);
    }

    private static readonly HashSet<string> SucceededStatuses = new(StringComparer.Ordinal)
    {
        OrderStateMachine.GiaoThanhCong, "Đã hoàn thành"
    };

    private static readonly HashSet<string> WarehouseStatuses = new(StringComparer.Ordinal)
    {
        OrderStateMachine.MoiTao, OrderStateMachine.DaNhapKho, WarehouseRules.Held
    };

    private static readonly HashSet<string> InTransitStatuses = new(StringComparer.Ordinal)
    {
        OrderStateMachine.DangGiaoHang, "Đang giao",
        OrderStateMachine.DaPhanCong,
        OrderStateMachine.ChoShipperNhan,
        OrderStateMachine.ChoXuatPhat,
        OrderStateMachine.ChoChuyenKho,
        OrderStateMachine.DangChuyenKho
    };

    private static List<DashboardStatusGroup> BuildStatusGroups(IEnumerable<(string Status, int Count)> statusCounts)
    {
        int succeeded = 0, warehouse = 0, inTransit = 0, returnIssue = 0;
        foreach (var (status, count) in statusCounts)
        {
            if (SucceededStatuses.Contains(status)) succeeded += count;
            else if (WarehouseStatuses.Contains(status)) warehouse += count;
            else if (InTransitStatuses.Contains(status)) inTransit += count;
            else returnIssue += count;
        }

        return
        [
            new("Giao thành công", succeeded, "#059669"),
            new("Đang xử lý tại kho", warehouse, "#0284C7"),
            new("Đang điều phối & giao", inTransit, "#D97706"),
            new("Hoàn hàng & sự cố", returnIssue, "#DC2626"),
        ];
    }

    internal static string GetStatusGroupColor(string? status)
    {
        if (status != null)
        {
            if (SucceededStatuses.Contains(status)) return "#059669";
            if (WarehouseStatuses.Contains(status)) return "#0284C7";
            if (InTransitStatuses.Contains(status)) return "#D97706";
        }
        return "#DC2626";
    }

    private async Task<double> GetDeliverySuccessRate()
    {
        var results = _context.HanhTrinhDonHangs.Where(p => p.LoaiNhiemVu == DeliveryTaskKind.Customer
            && (p.TrangThai == DeliveryJourneyState.Succeeded || p.TrangThai == DeliveryJourneyState.Failed || p.TrangThai == "Thành công"));
        var counts = await results.GroupBy(_ => 1)
            .Select(g => new { Total = g.Count(), Success = g.Count(p => p.TrangThai != DeliveryJourneyState.Failed) })
            .SingleOrDefaultAsync();
        return counts == null ? 0 : Math.Round((double)counts.Success / counts.Total * 100, 1);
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

        var stampResult = lockoutEndResult.Succeeded && isActive
            ? await _userManager.UpdateSecurityStampAsync(staff.User)
            : lockoutEndResult;
        if (!lockoutEnabledResult.Succeeded || !lockoutEndResult.Succeeded || !stampResult.Succeeded)
        {
            await transaction.RollbackAsync();
            var errors = lockoutEnabledResult.Errors.Concat(lockoutEndResult.Errors).Concat(stampResult.Errors);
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
        var now = DateTime.Now;
        ViewBag.Warehouses = await _context.KhoHangs
            .Where(k => k.TrangThai == "Hoạt động")
            .OrderBy(k => k.TenKho)
            .ToListAsync();

        var assignments = await _context.PhanCongKhos
            .Include(p => p.NhanVien)
            .Include(p => p.KhoHang)
            .OrderByDescending(p => p.TrangThai == "Hoạt động" && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
            .ThenByDescending(p => p.NgayBatDau)
            .ToListAsync();

        var assignedShipperIds = assignments
            .Where(p => p.TrangThai == "Hoạt động" && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
            .Select(p => p.MaNhanVien)
            .ToHashSet();

        ViewBag.Shippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.Shipper
                && n.TrangThaiLamViec == "Đang làm việc"
                && !assignedShipperIds.Contains(n.MaNhanVien))
            .OrderBy(n => n.HoTen)
            .ToListAsync();

        var activeRouteRows = await _context.PhanCongTuyens
            .Include(p => p.TuyenGiao)
            .Where(p => p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
            .ToListAsync();
        ViewBag.ActiveRoutesByShipper = activeRouteRows
            .GroupBy(p => p.MaNhanVien)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.TuyenGiao?.TenTuyen ?? x.MaTuyen).Distinct().ToList());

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
        ViewBag.TransferShippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc")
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
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var adminId = await _context.NhanViens
            .Where(n => n.UserId == userId)
            .Select(n => n.MaNhanVien)
            .FirstOrDefaultAsync();
        if (adminId == null) return Forbid();

        var result = await WarehouseTransferService.CreateAsync(
            _context, _deliveryShiftService, adminId, maDonHang, maKhoDich, maShipperLienKho, ghiChu, DateTime.Now, userId,
            enforceDestinationCapacity: true);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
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

    private async Task<bool> HasActiveShipperObligationsAsync(string maNhanVien)
    {
        var hasOpenBatch = await _context.DotGiaoHangs.AnyAsync(b =>
            DeliveryBatchState.ActiveStates.Contains(b.TrangThai)
            && b.PhanCongCa != null
            && b.PhanCongCa.MaNhanVien == maNhanVien);
        if (hasOpenBatch) return true;

        var hasActiveJourney = await _context.HanhTrinhDonHangs.AnyAsync(h =>
            h.MaNhanVien == maNhanVien
            && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai));
        if (hasActiveJourney) return true;

        return await _context.LenhChuyenKhos.AnyAsync(l =>
            l.MaShipperLienKho == maNhanVien
            && WarehouseTransferState.ActiveStates.Contains(l.TrangThai));
    }

    [HttpPost]
    public async Task<IActionResult> AssignWarehouse(string maNhanVien, string maKhoHang)
    {
        var employee = await _context.NhanViens.FirstOrDefaultAsync(n =>
            n.MaNhanVien == maNhanVien && n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc");
        var warehouseExists = await _context.KhoHangs.AnyAsync(k => k.MaKhoHang == maKhoHang && k.TrangThai == "Hoạt động");
        if (employee == null || !warehouseExists)
        {
            TempData["Error"] = "Nhân viên không hợp lệ hoặc kho không đang hoạt động.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }

        var now = DateTime.Now;
        var activeAssignment = await _context.PhanCongKhos
            .Include(p => p.KhoHang)
            .FirstOrDefaultAsync(p => p.MaNhanVien == maNhanVien
                && p.TrangThai == "Hoạt động"
                && p.NgayBatDau <= now
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
        if (activeAssignment != null)
        {
            TempData["Error"] = $"Shipper này đang trực thuộc {activeAssignment.KhoHang?.TenKho ?? activeAssignment.MaKhoHang}. Vui lòng dùng nút Chuyển kho hoặc Kết thúc phân công cũ trước.";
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

        var warehouseRoutes = await _context.TuyenGiaos
            .Where(t => t.MaKhoHang == maKhoHang)
            .OrderBy(t => t.TenTuyen)
            .ToListAsync();

        string successMessage = "Phân công kho thành công.";
        if (warehouseRoutes.Count == 1)
        {
            var autoRoute = warehouseRoutes[0];
            var hasRoute = await _context.PhanCongTuyens.AnyAsync(p =>
                p.MaNhanVien == maNhanVien && p.MaTuyen == autoRoute.MaTuyen
                && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
            if (!hasRoute)
            {
                _context.PhanCongTuyens.Add(new PhanCongTuyen
                {
                    MaPhanCongTuyen = "PCT" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
                    MaNhanVien = maNhanVien,
                    MaTuyen = autoRoute.MaTuyen,
                    NgayBatDau = now
                });
            }
            successMessage = $"Phân công kho thành công và tự động gán tuyến {autoRoute.TenTuyen}.";
        }
        else if (warehouseRoutes.Count > 1)
        {
            successMessage = $"Phân công kho thành công. Kho này có {warehouseRoutes.Count} tuyến — bạn có thể chọn tuyến cụ thể tại mục Phân công giao.";
        }

        await AddAdminAuditAsync("Phân công kho", $"Nhân viên: {maNhanVien}; Kho: {maKhoHang}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = successMessage;
        return RedirectToAction(nameof(WarehouseAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> TransferWarehouse(string maPhanCongKho, string maKhoHangMoi)
    {
        var now = DateTime.Now;
        var current = await _context.PhanCongKhos
            .Include(p => p.NhanVien)
            .Include(p => p.KhoHang)
            .FirstOrDefaultAsync(p => p.MaPhanCongKho == maPhanCongKho
                && p.TrangThai == "Hoạt động"
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
        var newWarehouse = await _context.KhoHangs.FirstOrDefaultAsync(k => k.MaKhoHang == maKhoHangMoi && k.TrangThai == "Hoạt động");
        if (current == null || newWarehouse == null)
        {
            TempData["Error"] = "Phân công hiện tại không hợp lệ hoặc kho mới không đang hoạt động.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }
        if (current.MaKhoHang == maKhoHangMoi)
        {
            TempData["Error"] = "Shipper đang thuộc kho này rồi. Vui lòng chọn kho khác.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }
        if (await HasActiveShipperObligationsAsync(current.MaNhanVien))
        {
            TempData["Error"] = "Shipper đang có đợt giao chưa đóng, đơn đang giao hoặc lệnh chuyển liên kho đang xử lý. Vui lòng hoàn tất và đóng đợt trước khi chuyển kho.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        current.NgayKetThuc = now;
        current.TrangThai = "Đã kết thúc";

        var oldRoutes = await _context.PhanCongTuyens
            .Include(p => p.TuyenGiao)
            .Where(p => p.MaNhanVien == current.MaNhanVien
                && p.NgayBatDau <= now
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now)
                && (p.TuyenGiao == null || p.TuyenGiao.MaKhoHang != maKhoHangMoi))
            .ToListAsync();
        foreach (var oldRoute in oldRoutes)
        {
            oldRoute.NgayKetThuc = now;
        }

        _context.PhanCongKhos.Add(new PhanCongKho
        {
            MaPhanCongKho = "PCK" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
            MaNhanVien = current.MaNhanVien,
            MaKhoHang = maKhoHangMoi,
            NgayBatDau = now,
            TrangThai = "Hoạt động"
        });

        var newRoutes = await _context.TuyenGiaos
            .Where(t => t.MaKhoHang == maKhoHangMoi)
            .OrderBy(t => t.TenTuyen)
            .ToListAsync();

        string successMessage = $"Đã chuyển {current.NhanVien?.HoTen} sang {newWarehouse.TenKho}.";
        if (newRoutes.Count == 1)
        {
            var autoRoute = newRoutes[0];
            var hasRoute = await _context.PhanCongTuyens.AnyAsync(p =>
                p.MaNhanVien == current.MaNhanVien && p.MaTuyen == autoRoute.MaTuyen
                && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
            if (!hasRoute)
            {
                _context.PhanCongTuyens.Add(new PhanCongTuyen
                {
                    MaPhanCongTuyen = "PCT" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
                    MaNhanVien = current.MaNhanVien,
                    MaTuyen = autoRoute.MaTuyen,
                    NgayBatDau = now
                });
            }
            successMessage = $"Đã chuyển {current.NhanVien?.HoTen} sang {newWarehouse.TenKho} và tự động gán tuyến {autoRoute.TenTuyen}.";
        }
        else if (newRoutes.Count > 1)
        {
            successMessage = $"Đã chuyển {current.NhanVien?.HoTen} sang {newWarehouse.TenKho}. Kho mới có {newRoutes.Count} tuyến — vui lòng chọn tuyến tại mục Phân công giao.";
        }

        await AddAdminAuditAsync("Chuyển kho Shipper", $"Shipper: {current.MaNhanVien}; Từ: {current.MaKhoHang}; Sang: {maKhoHangMoi}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = successMessage;
        return RedirectToAction(nameof(WarehouseAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> EndWarehouseAssignment(string maPhanCongKho)
    {
        var now = DateTime.Now;
        var current = await _context.PhanCongKhos
            .Include(p => p.NhanVien)
            .Include(p => p.KhoHang)
            .FirstOrDefaultAsync(p => p.MaPhanCongKho == maPhanCongKho
                && p.TrangThai == "Hoạt động"
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
        if (current == null)
        {
            TempData["Error"] = "Không tìm thấy phân công kho đang hoạt động.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }
        if (await HasActiveShipperObligationsAsync(current.MaNhanVien))
        {
            TempData["Error"] = "Shipper đang có đợt giao chưa đóng, đơn đang giao hoặc lệnh chuyển liên kho đang xử lý. Vui lòng hoàn tất và đóng đợt trước khi kết thúc phân công kho.";
            return RedirectToAction(nameof(WarehouseAssignments));
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        current.NgayKetThuc = now;
        current.TrangThai = "Đã kết thúc";

        var oldRoutes = await _context.PhanCongTuyens
            .Include(p => p.TuyenGiao)
            .Where(p => p.MaNhanVien == current.MaNhanVien
                && p.NgayBatDau <= now
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now)
                && (p.TuyenGiao == null || p.TuyenGiao.MaKhoHang == null || p.TuyenGiao.MaKhoHang == current.MaKhoHang))
            .ToListAsync();
        foreach (var oldRoute in oldRoutes)
        {
            oldRoute.NgayKetThuc = now;
        }

        await AddAdminAuditAsync("Kết thúc phân công kho", $"Shipper: {current.MaNhanVien}; Kho: {current.MaKhoHang}");
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        TempData["Success"] = $"Đã kết thúc phân công kho của {current.NhanVien?.HoTen}. Shipper đã sẵn sàng để gán kho mới.";
        return RedirectToAction(nameof(WarehouseAssignments));
    }

    public async Task<IActionResult> DeliveryAssignments()
    {
        var now = DateTime.Now;
        var blockedOrderIds = DeliveryBatchState.OrdersInUnclosedBatches(_context.HanhTrinhDonHangs);
        ViewBag.Routes = await _context.TuyenGiaos
            .Include(t => t.KhoHang)
            .OrderBy(t => t.TenTuyen)
            .ToListAsync();
        ViewBag.MissingRouteJourneys = await _context.HanhTrinhDonHangs
            .Where(h => h.MaTuyen == null && (h.TrangThai == DeliveryJourneyState.WaitingForPickup
                || h.TrangThai == DeliveryJourneyState.LegacyWaitingForPickup))
            .ToListAsync();
        var orders = await _context.DonHangs
            .Include(d => d.TonKhos.Where(t => t.TrangThai == "Trong kho"))
                .ThenInclude(t => t.KhoHang)
            .Where(d => (d.TrangThaiDonHang == OrderStateMachine.DaNhapKho || d.TrangThaiDonHang == DeliveryTaskKind.AwaitingSenderReturn)
                && !blockedOrderIds.Contains(d.MaDonHang))
            .OrderBy(d => d.ThoiGianTao)
            .ToListAsync();
        ViewBag.Shippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc")
            .OrderBy(n => n.HoTen)
            .ToListAsync();
        var activeWhRows = await _context.PhanCongKhos
            .Include(p => p.KhoHang)
            .Where(p => p.TrangThai == "Hoạt động" && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
            .ToListAsync();
        ViewBag.ShipperWarehouses = activeWhRows
            .GroupBy(p => p.MaNhanVien)
            .ToDictionary(g => g.Key, g => g.Select(x => x.MaKhoHang).Distinct().ToList());
        ViewBag.ShipperWarehouseNames = activeWhRows
            .GroupBy(p => p.MaNhanVien)
            .ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => x.KhoHang?.TenKho ?? x.MaKhoHang).Distinct()));
        var activeRouteRows = await _context.PhanCongTuyens
            .Where(p => p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
            .ToListAsync();
        ViewBag.ShipperRoutes = activeRouteRows
            .GroupBy(p => p.MaNhanVien)
            .ToDictionary(g => g.Key, g => g.Select(x => x.MaTuyen).Distinct().ToList());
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
        var actor = await CurrentAdminIdAsync();
        if (actor == null) return Forbid();
        var error = await _operations.AssignAsync(maDonHang, maNhanVien, maTuyen, actor);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã phân công giao khách.";
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> AssignDeliveryRoute(string maNhanVien, string maTuyen)
    {
        var route = await _context.TuyenGiaos.FirstOrDefaultAsync(t => t.MaTuyen == maTuyen);
        var employeeExists = await _context.NhanViens.AnyAsync(n => n.MaNhanVien == maNhanVien
            && n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc");
        if (route == null || !employeeExists)
        {
            TempData["Error"] = "Tuyến hoặc Shipper không hợp lệ.";
            return RedirectToAction(nameof(DeliveryAssignments));
        }
        var now = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(route.MaKhoHang))
        {
            var activeWarehouseIds = await _context.PhanCongKhos
                .Where(p => p.MaNhanVien == maNhanVien
                    && p.TrangThai == "Hoạt động"
                    && p.NgayBatDau <= now
                    && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
                .Select(p => p.MaKhoHang)
                .ToListAsync();
            if (activeWarehouseIds.Count == 0)
            {
                TempData["Error"] = "Shipper chưa được phân công kho. Vui lòng phân công kho trước khi chọn tuyến.";
                return RedirectToAction(nameof(DeliveryAssignments));
            }
            if (!activeWarehouseIds.Contains(route.MaKhoHang))
            {
                TempData["Error"] = "Tuyến giao này không thuộc kho mà Shipper đang phụ trách. Chỉ được chọn tuyến cùng kho.";
                return RedirectToAction(nameof(DeliveryAssignments));
            }
        }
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
        var actor = await CurrentAdminIdAsync();
        if (actor == null) return Forbid();
        var error = await _operations.WithdrawExpiredAsync(maDotGiaoHang, actor);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã giải phóng phân công chưa nhận; hàng đã nhận vẫn cần bàn giao.";
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> CloseDeliveryBatch(string maDotGiaoHang)
    {
        var actor = await CurrentAdminIdAsync();
        if (actor == null) return Forbid();
        var error = await _operations.CloseBatchAsync(maDotGiaoHang, actor);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã đóng đợt, đối chiếu hàng và ghi nhận COD đang giữ.";
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    private Task<string?> CurrentAdminIdAsync() => _context.NhanViens.Where(n => n.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier)
        && n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc").Select(n => n.MaNhanVien).FirstOrDefaultAsync();

    public async Task<IActionResult> ShiftOperations()
    {
        ViewBag.Handovers = await _context.TaskHandovers.AsNoTracking().Include(b => b.HanhTrinhNguon).ThenInclude(h => h!.DonHang)
            .OrderByDescending(b => b.ThoiGianTao).Take(200).ToListAsync();
        ViewBag.Running = await _context.HanhTrinhDonHangs.AsNoTracking().Include(h => h.DonHang)
            .Where(h => h.TrangThai == DeliveryJourneyState.Delivering).OrderBy(h => h.ThoiGianTiepNhan).Take(200).ToListAsync();
        ViewBag.Shippers = await _context.NhanViens.Where(n => n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc").ToListAsync();
        return View(await _context.PhanCongCas.AsNoTracking().Include(p => p.CaLamViec).Include(p => p.NhanVien)
            .OrderByDescending(p => p.NgayLam).Take(200).ToListAsync());
    }

    [HttpPost]
    public async Task<IActionResult> ExtendShift(string maPhanCongCa, DateTime denLuc, string lyDo)
    {
        var actor = await CurrentAdminIdAsync(); if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Ngày giờ gia hạn không hợp lệ." : await _operations.ExtendShiftAsync(maPhanCongCa, actor, denLuc, lyDo);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã duyệt thời hạn nhận nhiệm vụ mới.";
        return RedirectToAction(nameof(ShiftOperations));
    }

    [HttpPost]
    public async Task<IActionResult> CloseShift(string maPhanCongCa, string ghiChu)
    {
        var actor = await CurrentAdminIdAsync(); if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Ghi chú không hợp lệ." : await _operations.CloseShiftAsync(maPhanCongCa, actor, ghiChu);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã chốt ca, lưu bàn giao và COD giữ để đối soát sau.";
        return RedirectToAction(nameof(ShiftOperations));
    }

    [HttpPost]
    public async Task<IActionResult> ApproveTaskHandover(string maHanhTrinh, string? maShipperNhan, string lyDo)
    {
        var actor = await CurrentAdminIdAsync(); if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Thông tin bàn giao không hợp lệ." : await _operations.ApproveHandoverAsync(maHanhTrinh, actor, string.IsNullOrWhiteSpace(maShipperNhan) ? null : maShipperNhan, lyDo);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã phê duyệt. Shipper giao và người nhận cần xác nhận bàn giao.";
        return RedirectToAction(nameof(ShiftOperations));
    }

    [HttpPost]
    public async Task<IActionResult> CancelTaskHandover(string maBanGiao, string lyDo, int? soKienConGiu)
    {
        var actor = await CurrentAdminIdAsync(); if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Thông tin hủy không hợp lệ." : await _operations.CancelHandoverAsync(maBanGiao, actor, lyDo, soKienConGiu);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã hủy bàn giao; trách nhiệm vẫn ở Shipper đang giữ hàng.";
        return RedirectToAction(nameof(ShiftOperations));
    }

    [HttpPost]
    public async Task<IActionResult> MarkSenderReturn(string maDonHang, string lyDo, bool loiVanChuyen)
    {
        var actor = await CurrentAdminIdAsync(); if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Lý do không hợp lệ." : await _operations.MarkSenderReturnAsync(maDonHang, actor, lyDo, loiVanChuyen);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã duyệt hoàn người gửi và ghi riêng phí hoàn, không khấu trừ COD.";
        return RedirectToAction(nameof(DeliveryAssignments));
    }

    [HttpPost]
    public async Task<IActionResult> AssignSenderReturn(string maDonHang, string maNhanVien, string maTuyen)
    {
        var actor = await CurrentAdminIdAsync(); if (actor == null) return Forbid();
        var error = !ModelState.IsValid ? "Phân công không hợp lệ." : await _operations.AssignAsync(maDonHang, maNhanVien, maTuyen, actor, true);
        TempData[error == null ? "Success" : "Error"] = error ?? "Đã phân công nhiệm vụ hoàn người gửi.";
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

        maKhoHang = maKhoHang.Trim();
        tenKho = tenKho.Trim();
        var cleanAddress = diaChiKho?.Trim();
        var cleanStatus = string.IsNullOrWhiteSpace(trangThai) ? "Hoạt động" : trangThai.Trim();
        if (maKhoHang.Length > 20 || tenKho.Length > 100 || cleanAddress?.Length > 255 || cleanStatus.Length > 50)
        {
            TempData["Error"] = "Thông tin kho hàng vượt quá độ dài cho phép.";
            return RedirectToAction(nameof(Warehouses));
        }

        if (dienTichKho < 0 || sucChuaKho <= 0)
        {
            TempData["Error"] = "Diện tích kho phải >= 0 và sức chứa kho phải lớn hơn 0.";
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
            MaKhoHang = maKhoHang,
            TenKho = tenKho,
            DiaChiKho = cleanAddress,
            DienTichKho = dienTichKho,
            SucChuaKho = sucChuaKho,
            TrangThai = cleanStatus
        };
        _context.KhoHangs.Add(warehouse);
        try
        {
            await _context.SaveChangesAsync();
            TempData["Success"] = "Thêm kho hàng mới thành công!";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Không thể thêm kho hàng vì mã kho bị trùng hoặc dữ liệu không hợp lệ.";
        }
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

        maNhomHang = maNhomHang.Trim();
        tenNhomHang = tenNhomHang.Trim();
        var cleanDesc = moTa?.Trim();
        if (maNhomHang.Length > 20 || tenNhomHang.Length > 100 || cleanDesc?.Length > 200)
        {
            TempData["Error"] = "Thông tin nhóm hàng vượt quá độ dài cho phép.";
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
            MaNhomHang = maNhomHang,
            TenNhomHang = tenNhomHang,
            MoTa = cleanDesc
        };
        _context.NhomHangs.Add(category);
        try
        {
            await _context.SaveChangesAsync();
            TempData["Success"] = "Thêm nhóm hàng mới thành công!";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Không thể thêm nhóm hàng vì mã nhóm hàng bị trùng hoặc dữ liệu không hợp lệ.";
        }
        return RedirectToAction(nameof(Categories));
    }

    // --- Delivery Routes Management ---
    public async Task<IActionResult> Routes()
    {
        ViewBag.Warehouses = await _context.KhoHangs.OrderBy(k => k.TenKho).ToListAsync();
        var routes = await _context.TuyenGiaos
            .Include(t => t.KhoHang)
            .OrderBy(t => t.MaTuyen)
            .ToListAsync();
        return View(routes);
    }

    [HttpPost]
    public async Task<IActionResult> CreateRoute(string maTuyen, string tenTuyen, string khuVuc, string moTa, string? maKhoHang = null)
    {
        if (string.IsNullOrWhiteSpace(maTuyen) || string.IsNullOrWhiteSpace(tenTuyen) || string.IsNullOrWhiteSpace(khuVuc))
        {
            TempData["Error"] = "Mã tuyến, tên tuyến và khu vực không được để trống.";
            return RedirectToAction(nameof(Routes));
        }

        maTuyen = maTuyen.Trim();
        tenTuyen = tenTuyen.Trim();
        khuVuc = khuVuc.Trim();
        var cleanDesc = moTa?.Trim();
        var cleanWarehouseId = string.IsNullOrWhiteSpace(maKhoHang) ? null : maKhoHang.Trim();
        if (maTuyen.Length > 20 || tenTuyen.Length > 100 || khuVuc.Length > 100 || cleanDesc?.Length > 255 || cleanWarehouseId?.Length > 20)
        {
            TempData["Error"] = "Thông tin tuyến đường vượt quá độ dài cho phép.";
            return RedirectToAction(nameof(Routes));
        }

        if (cleanWarehouseId != null && !await _context.KhoHangs.AnyAsync(k => k.MaKhoHang == cleanWarehouseId))
        {
            TempData["Error"] = "Kho phụ trách không tồn tại trong hệ thống.";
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
            MaTuyen = maTuyen,
            TenTuyen = tenTuyen,
            KhuVuc = khuVuc,
            MoTa = cleanDesc,
            MaKhoHang = cleanWarehouseId
        };
        _context.TuyenGiaos.Add(route);
        try
        {
            await _context.SaveChangesAsync();
            TempData["Success"] = "Thêm tuyến giao mới thành công!";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Không thể thêm tuyến đường vì mã tuyến bị trùng hoặc dữ liệu không hợp lệ.";
        }
        return RedirectToAction(nameof(Routes));
    }

    // --- Work Shifts Management ---
    public async Task<IActionResult> Shifts()
    {
        var shifts = await _context.CaLamViecs.OrderBy(c => c.GioBatDau).ToListAsync();
        ViewBag.Shippers = await _context.NhanViens
            .Where(n => n.ChucVu == RoleNames.Shipper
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
    public async Task<IActionResult> AssignShift(string maCa, string maNhanVien, DateTime ngayLam, decimal? gioiHanKhoiLuong = null)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var workDate = ngayLam.Date;
        var shift = await _context.CaLamViecs.FirstOrDefaultAsync(c => c.MaCa == maCa);
        // Serialize assignments for one Shipper, including when no previous assignment exists.
        var shipper = await _context.NhanViens
            .FromSqlInterpolated($"SELECT * FROM [NhanVien] WITH (UPDLOCK, HOLDLOCK) WHERE [MaNhanVien] = {maNhanVien}")
            .FirstOrDefaultAsync(n =>
                n.MaNhanVien == maNhanVien
                && n.ChucVu == RoleNames.Shipper
                && n.TrangThaiLamViec == "Đang làm việc");
        if (!ModelState.IsValid || shift == null || shipper == null || workDate == default || gioiHanKhoiLuong is <= 0 or > 99999999.99m)
        {
            TempData["Error"] = "Ca làm việc hoặc Shipper không hợp lệ.";
            return RedirectToAction(nameof(Shifts));
        }

        var nearbyAssignments = await _context.PhanCongCas
            .Include(p => p.CaLamViec)
            .Where(p => p.MaNhanVien == maNhanVien
                && ((p.NgayLam >= workDate.AddDays(-1) && p.NgayLam < workDate.AddDays(2)) || p.ChoPhepNhanDen >= workDate))
            .ToListAsync();
        if (nearbyAssignments.Any(p => p.CaLamViec != null
            && (DeliveryShiftService.Overlaps(shift, workDate, p.CaLamViec, p.NgayLam)
                || (p.ChoPhepNhanDen != null && p.MaNguoiGiaHan != null && p.ChoPhepNhanDen > DeliveryShiftService.GetWindow(shift, workDate).Start
                    && DeliveryShiftService.GetWindow(p.CaLamViec, p.NgayLam).Start < DeliveryShiftService.GetWindow(shift, workDate).End))))
        {
            TempData["Error"] = "Shipper đã có ca làm việc trùng thời gian.";
            return RedirectToAction(nameof(Shifts));
        }

        _context.PhanCongCas.Add(new PhanCongCa
        {
            MaPhanCongCa = "PCC" + Guid.NewGuid().ToString("N")[..15].ToUpperInvariant(),
            MaCa = shift.MaCa,
            MaNhanVien = shipper.MaNhanVien,
            NgayLam = workDate,
            GioiHanKhoiLuong = gioiHanKhoiLuong,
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
    public async Task<IActionResult> AuditLogs(DateTime? date = null)
    {
        var query = _context.NhatKyHeThongs
            .Include(l => l.NhanVien)
            .Include(l => l.NguoiThucHien)
            .AsQueryable();

        if (date.HasValue)
        {
            var startOfDay = date.Value.Date;
            var endOfDay = startOfDay.AddDays(1);
            query = query.Where(l => l.ThoiGian >= startOfDay && l.ThoiGian < endOfDay);
            ViewBag.SelectedDate = startOfDay.ToString("yyyy-MM-dd");
        }

        var logs = await query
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
        var codBalances = (await new CodLedgerService(_context).Accounts().AsNoTracking().ToListAsync()).Select(CodLedgerService.Balance).ToList();
        ViewBag.ReturnFees = await _context.DonHangs.Where(d=>d.TrangThaiDonHang==DeliveryTaskKind.Returned).SumAsync(d=>d.PhiHoanNguoiGui??0);
        ViewBag.ByStatus = byStatus.Select(x => new { x.TrangThai, x.SoLuong, x.TongPhi }).ToList<dynamic>();
        ViewBag.StatusGroups = BuildStatusGroups(byStatus.Select(x => (x.TrangThai, x.SoLuong)));
        ViewBag.ByMonth = byMonth.Select(x => new { x.Year, x.Month, x.SoLuong, x.TongPhi }).ToList<dynamic>();
        ViewBag.ByShipper = byShipper.Select(x => new { x.TenNhanVien, x.TongDon, x.ThanhCong, x.ThatBai }).ToList<dynamic>();
        ViewBag.TongDonHang = tongDonHang;
        ViewBag.TongDoanhThu = tongDoanhThu;
        ViewBag.TongPhiGiao = tongPhiGiao;
        ViewBag.TongCodDaThu = codBalances.Where(b=>b.Known).Sum(b=>b.Collected);
        ViewBag.TongCodChoNop = codBalances.Sum(b=>b.Held);
        ViewBag.TongCodDaNop = codBalances.Sum(b=>b.Received);
        ViewBag.TongCodDaDoiSoat = codBalances.Sum(b=>b.Approved);
        ViewBag.SoKhoanCodCanKiemTra = codBalances.Count(b=>!b.Known);
        ViewBag.DonThanhCong = donThanhCong;
        ViewBag.DonThatBai = donThatBai;
        ViewBag.NgayXuatBaoCao = DateTime.Now;

        return View();
    }

    [HttpPost]
    public IActionResult ConfirmCodRemittance(string maThanhToan) => RedirectToAction("Index", "Cod");

    [HttpPost]
    public IActionResult ReconcileCod(string maThanhToan) => RedirectToAction("Index", "Cod");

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

        var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (staff.UserId == currentUserId && chucVu != RoleNames.Admin)
        {
            TempData["Error"] = "Bạn không thể tự hạ quyền tài khoản Admin đang đăng nhập.";
            return RedirectToAction(nameof(Staff));
        }

        if (staff.ChucVu == RoleNames.Admin && chucVu != RoleNames.Admin)
        {
            var hasOtherActiveAdmin = await _context.NhanViens.AnyAsync(n =>
                n.MaNhanVien != staff.MaNhanVien
                && n.ChucVu == RoleNames.Admin
                && n.TrangThaiLamViec == "Đang làm việc");
            if (!hasOtherActiveAdmin)
            {
                TempData["Error"] = "Không thể hạ quyền Admin duy nhất đang hoạt động của hệ thống.";
                return RedirectToAction(nameof(Staff));
            }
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

        tenKho = tenKho.Trim();
        var cleanAddress = diaChiKho?.Trim();
        var cleanStatus = string.IsNullOrWhiteSpace(trangThai) ? "Hoạt động" : trangThai.Trim();
        if (tenKho.Length > 100 || cleanAddress?.Length > 255 || cleanStatus.Length > 50)
        {
            TempData["Error"] = "Thông tin kho hàng vượt quá độ dài cho phép.";
            return RedirectToAction(nameof(Warehouses));
        }

        if (dienTichKho < 0 || sucChuaKho <= 0)
        {
            TempData["Error"] = "Diện tích kho phải >= 0 và sức chứa kho phải lớn hơn 0.";
            return RedirectToAction(nameof(Warehouses));
        }

        warehouse.TenKho = tenKho;
        warehouse.DiaChiKho = cleanAddress;
        warehouse.DienTichKho = dienTichKho;
        warehouse.SucChuaKho = sucChuaKho;
        warehouse.TrangThai = cleanStatus;

        try
        {
            await _context.SaveChangesAsync();
            TempData["Success"] = "Cập nhật kho hàng thành công!";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Không thể cập nhật kho hàng vì dữ liệu không hợp lệ.";
        }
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

        tenNhomHang = tenNhomHang.Trim();
        var cleanDesc = moTa?.Trim();
        if (tenNhomHang.Length > 100 || cleanDesc?.Length > 200)
        {
            TempData["Error"] = "Thông tin nhóm hàng vượt quá độ dài cho phép.";
            return RedirectToAction(nameof(Categories));
        }

        category.TenNhomHang = tenNhomHang;
        category.MoTa = cleanDesc;

        try
        {
            await _context.SaveChangesAsync();
            TempData["Success"] = "Cập nhật nhóm hàng thành công!";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Không thể cập nhật nhóm hàng vì dữ liệu không hợp lệ.";
        }
        return RedirectToAction(nameof(Categories));
    }

    [HttpPost]
    public async Task<IActionResult> EditRoute(string maTuyen, string tenTuyen, string khuVuc, string moTa, string? maKhoHang = null)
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

        tenTuyen = tenTuyen.Trim();
        khuVuc = khuVuc.Trim();
        var cleanDesc = moTa?.Trim();
        var cleanWarehouseId = string.IsNullOrWhiteSpace(maKhoHang) ? null : maKhoHang.Trim();
        if (tenTuyen.Length > 100 || khuVuc.Length > 100 || cleanDesc?.Length > 255 || cleanWarehouseId?.Length > 20)
        {
            TempData["Error"] = "Thông tin tuyến đường vượt quá độ dài cho phép.";
            return RedirectToAction(nameof(Routes));
        }

        if (cleanWarehouseId != null && !await _context.KhoHangs.AnyAsync(k => k.MaKhoHang == cleanWarehouseId))
        {
            TempData["Error"] = "Kho phụ trách không tồn tại trong hệ thống.";
            return RedirectToAction(nameof(Routes));
        }

        var oldWarehouseId = route.MaKhoHang;
        var now = DateTime.Now;
        var closedRouteCount = 0;

        if (cleanWarehouseId != null && !string.Equals(oldWarehouseId, cleanWarehouseId, StringComparison.Ordinal))
        {
            var hasActiveJourneyOnRoute = await _context.HanhTrinhDonHangs.AnyAsync(h =>
                h.MaTuyen == route.MaTuyen
                && DeliveryJourneyState.ActiveStates.Contains(h.TrangThai));
            if (hasActiveJourneyOnRoute)
            {
                TempData["Error"] = "Không thể đổi kho phụ trách vì đang có Shipper thực hiện đơn trên tuyến này.";
                return RedirectToAction(nameof(Routes));
            }

            var activeAssignments = await _context.PhanCongTuyens
                .Where(p => p.MaTuyen == route.MaTuyen
                    && p.NgayBatDau <= now
                    && (p.NgayKetThuc == null || p.NgayKetThuc >= now))
                .ToListAsync();
            if (activeAssignments.Count > 0)
            {
                var allowedShippers = await _context.PhanCongKhos
                    .Where(k => k.MaKhoHang == cleanWarehouseId
                        && k.TrangThai == "Hoạt động"
                        && k.NgayBatDau <= now
                        && (k.NgayKetThuc == null || k.NgayKetThuc >= now))
                    .Select(k => k.MaNhanVien)
                    .ToHashSetAsync();
                foreach (var assignment in activeAssignments.Where(a => !allowedShippers.Contains(a.MaNhanVien)))
                {
                    assignment.NgayKetThuc = now;
                    closedRouteCount++;
                }
            }
        }

        route.TenTuyen = tenTuyen;
        route.KhuVuc = khuVuc;
        route.MoTa = cleanDesc;
        route.MaKhoHang = cleanWarehouseId;

        try
        {
            await _context.SaveChangesAsync();
            TempData["Success"] = closedRouteCount > 0
                ? $"Cập nhật tuyến đường thành công! Đã tự động đóng {closedRouteCount} phân công tuyến của Shipper không thuộc kho mới."
                : "Cập nhật tuyến đường thành công!";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "Không thể cập nhật tuyến đường vì dữ liệu không hợp lệ.";
        }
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

        var stampResult = lockoutEndResult.Succeeded && !isLocked
            ? await _userManager.UpdateSecurityStampAsync(customer.User)
            : lockoutEndResult;
        if (!lockoutEnabledResult.Succeeded || !lockoutEndResult.Succeeded || !stampResult.Succeeded)
        {
            await transaction.RollbackAsync();
            var errors = lockoutEnabledResult.Errors.Concat(lockoutEndResult.Errors).Concat(stampResult.Errors);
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
