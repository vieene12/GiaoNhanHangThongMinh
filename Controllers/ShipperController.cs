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
public class ShipperController : Controller
{
    private const long MaxProofImageBytes = 5 * 1024 * 1024;
    private readonly ApplicationDbContext _context;
    private readonly IWebHostEnvironment _environment;
    private readonly DeliveryShiftService _deliveryShiftService;

    public ShipperController(
        ApplicationDbContext context,
        IWebHostEnvironment environment,
        DeliveryShiftService deliveryShiftService)
    {
        _context = context;
        _environment = environment;
        _deliveryShiftService = deliveryShiftService;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);
        
        if (shipper == null) return NotFound("Shipper profile not found.");

        var stats = new
        {
            AssignedCount = await _context.HanhTrinhDonHangs.CountAsync(p => p.MaNhanVien == shipper.MaNhanVien && (p.TrangThai == DeliveryJourneyState.WaitingForPickup || p.TrangThai == DeliveryJourneyState.LegacyWaitingForPickup || p.TrangThai == DeliveryJourneyState.Received)),
            DeliveringCount = await _context.HanhTrinhDonHangs.CountAsync(p => p.MaNhanVien == shipper.MaNhanVien && p.TrangThai == DeliveryJourneyState.Delivering),
            CompletedToday = await _context.HanhTrinhDonHangs.CountAsync(p => p.MaNhanVien == shipper.MaNhanVien && p.TrangThai == DeliveryJourneyState.Succeeded && p.ThoiGianHoanThanh >= DateTime.Today)
        };
        ViewBag.Stats = stats;

        return View();
    }

    public async Task<IActionResult> WorkSchedule()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var employee = await _context.NhanViens.SingleAsync(n => n.UserId == userId);
        var now = DateTime.Now;
        ViewBag.Warehouses = await _context.PhanCongKhos.Include(p => p.KhoHang)
            .Where(p => p.MaNhanVien == employee.MaNhanVien && p.TrangThai == "Hoạt động"
                && p.NgayBatDau <= now && (p.NgayKetThuc == null || p.NgayKetThuc >= now)).ToListAsync();
        ViewBag.Shifts = await _context.PhanCongCas.Include(p => p.CaLamViec)
            .Include(p => p.DotGiaoHangs).ThenInclude(d => d.HanhTrinhDonHangs)
            .Where(p => p.MaNhanVien == employee.MaNhanVien && p.NgayLam >= DateTime.Today.AddDays(-1))
            .OrderBy(p => p.NgayLam).ToListAsync();
        ViewBag.Returns = await _context.HanhTrinhDonHangs
            .Where(h => h.MaNhanVien == employee.MaNhanVien && h.TrangThai == DeliveryJourneyState.Failed
                && h.TrangThaiXuLyThatBai != FailedDeliveryResolutionState.Returned).ToListAsync();
        var payments = await _context.ThanhToans
            .Where(t => t.MaShipper == employee.MaNhanVien
                && (t.PhuongThucThanhToan == "COD" || t.PhuongThucThanhToan == "Tiền mặt (COD)"))
            .OrderByDescending(t => t.ThoiGianThanhToan).ToListAsync();
        return View(payments);
    }

    public async Task<IActionResult> MyDeliveries()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);

        if (shipper == null) return NotFound("Shipper profile not found.");
        
        var deliveries = await _context.HanhTrinhDonHangs
            .Include(p => p.DonHang)
            .ThenInclude(d => d!.KhachHang)
            .Where(p => p.MaNhanVien == shipper.MaNhanVien && DeliveryJourneyState.ActiveStates.Contains(p.TrangThai))
            .OrderByDescending(p => p.ThoiGianTiepNhan)
            .ToListAsync();

        ViewBag.ActiveBatch = await _context.DotGiaoHangs
                .Include(d => d.HanhTrinhDonHangs)
                .FirstOrDefaultAsync(d => d.PhanCongCa!.MaNhanVien == shipper.MaNhanVien
                    && DeliveryBatchState.ActiveStates.Contains(d.TrangThai));

        return View(deliveries);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = RoleNames.WarehouseShipper)]
    public async Task<IActionResult> StartDeliveryBatch(string maDotGiaoHang)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var employee = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId
            && n.ChucVu == RoleNames.WarehouseShipper && n.TrangThaiLamViec == "Đang làm việc");
        if (employee == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var batch = await _context.DotGiaoHangs
            .Include(d => d.PhanCongCa).ThenInclude(p => p!.CaLamViec)
            .Include(d => d.HanhTrinhDonHangs).ThenInclude(h => h.DonHang)
            .FirstOrDefaultAsync(d => d.MaDotGiaoHang == maDotGiaoHang
                && d.PhanCongCa!.MaNhanVien == employee.MaNhanVien);
        if (batch == null) return NotFound();
        var now = DateTime.Now;
        if (!DeliveryBatchState.CanStart(batch)
            || batch.PhanCongCa!.TrangThai != ShiftAssignmentState.Scheduled
            || !DeliveryShiftService.IsActive(batch.PhanCongCa, now)
            || batch.HanhTrinhDonHangs.Any(h => h.MaNhanVien != employee.MaNhanVien))
        {
            TempData["ErrorMessage"] = "Chỉ được bắt đầu trong ca còn hiệu lực, khi đợt có 1–20 đơn và tất cả đơn đã quét nhận.";
            return RedirectToAction(nameof(MyDeliveries));
        }

        foreach (var journey in batch.HanhTrinhDonHangs)
        {
            var exportExists = await _context.XuatKhos.AnyAsync(x => x.MaHanhTrinh == journey.MaHanhTrinh);
            var inStock = await _context.TonKhos.AnyAsync(t => t.MaDonHang == journey.MaDonHang && t.TrangThai == "Trong kho");
            if (!exportExists || inStock)
            {
                TempData["ErrorMessage"] = "Không thể bắt đầu: dữ liệu xuất kho của một hoặc nhiều đơn chưa đồng bộ.";
                return RedirectToAction(nameof(MyDeliveries));
            }
        }
        batch.TrangThai = DeliveryBatchState.Delivering;
        foreach (var journey in batch.HanhTrinhDonHangs)
        {
            OrderStateMachine.EnsureTransition(journey.DonHang!.TrangThaiDonHang, OrderStateMachine.DangGiaoHang);
            journey.DonHang.TrangThaiDonHang = OrderStateMachine.DangGiaoHang;
            journey.TrangThai = DeliveryJourneyState.Delivering;
        }
        _context.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            MaNhatKy = "LOG" + Guid.NewGuid().ToString("N")[..17].ToUpperInvariant(),
            MaNhanVien = employee.MaNhanVien, HanhDong = "Bắt đầu đợt giao hàng",
            DuLieuTacDong = $"Đợt: {batch.MaDotGiaoHang}; Số đơn: {batch.HanhTrinhDonHangs.Count}", ThoiGian = now
        });
        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            TempData["SuccessMessage"] = "Đã bắt đầu đợt giao. Đợt đã khóa nhận thêm đơn.";
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            TempData["ErrorMessage"] = "Dữ liệu vừa thay đổi. Vui lòng tải lại trước khi bắt đầu đợt.";
        }
        return RedirectToAction(nameof(MyDeliveries));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ScanToPickUp(string maHanhTrinh)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var currentShipper = await _context.NhanViens
            .FirstOrDefaultAsync(n => n.UserId == userId);

        if (currentShipper == null)
        {
            return Forbid();
        }

        var isAdmin = User.IsInRole(RoleNames.Admin);
        var assignment = await _context.HanhTrinhDonHangs
            .Include(p => p.DonHang)
            .FirstOrDefaultAsync(p => p.MaHanhTrinh == maHanhTrinh
                && (isAdmin || p.MaNhanVien == currentShipper.MaNhanVien));

        if (assignment == null) return NotFound();

        if (!DeliveryJourneyState.IsWaitingForPickup(assignment.TrangThai))
        {
            TempData["ErrorMessage"] = $"Không thể nhận đơn từ trạng thái '{assignment.TrangThai}'.";
            return RedirectToAction(nameof(MyDeliveries));
        }

        // 1. Tìm phân công tuyến đang hoạt động của Shipper này
        var storageRecord = await _context.TonKhos
            .Where(t => t.MaDonHang == assignment.MaDonHang && t.TrangThai == "Trong kho")
            .FirstOrDefaultAsync();

        if (storageRecord == null || string.IsNullOrEmpty(storageRecord.ViTriLuuTru))
        {
            TempData["ErrorMessage"] = "Lỗi: Không tìm thấy thông tin vị trí lưu trữ (kệ hàng) của đơn hàng này.";
            return RedirectToAction(nameof(MyDeliveries));
        }

        var pickupError = await CompletePickupAsync(assignment, currentShipper, storageRecord);
        if (pickupError != null)
        {
            TempData["ErrorMessage"] = pickupError;
            return RedirectToAction(nameof(MyDeliveries));
        }
        TempData["SuccessMessage"] = "Tiếp nhận đơn hàng thành công!";
        return RedirectToAction(nameof(MyDeliveries));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ScanOrderCode(string maDonHang)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);
        
        if (shipper == null) 
            return Json(new { success = false, message = "Không tìm thấy hồ sơ Shipper của bạn." });

        if (string.IsNullOrWhiteSpace(maDonHang))
            return Json(new { success = false, message = "Mã đơn hàng không hợp lệ." });

        // 1. Tìm đơn hàng
        var order = await _context.DonHangs
            .Include(d => d.KhachHang)
            .FirstOrDefaultAsync(d => d.MaDonHang == maDonHang);

        if (order == null)
            return Json(new { success = false, message = $"Không tìm thấy đơn hàng mã '{maDonHang}' trong hệ thống." });

        // Chỉ Shipper đã được Admin/kho phân công mới được nhận đơn.
        var assignment = await _context.HanhTrinhDonHangs
            .Where(p => p.MaDonHang == maDonHang)
            .OrderByDescending(p => p.ThoiGianTiepNhan)
            .FirstOrDefaultAsync();

        if (assignment == null)
        {
            return Json(new
            {
                success = false,
                message = $"Đơn hàng '{maDonHang}' chưa được phân công. Vui lòng liên hệ Admin hoặc kho."
            });
        }

        var isAdmin = User.IsInRole(RoleNames.Admin);
        if (!isAdmin && assignment.MaNhanVien != shipper.MaNhanVien)
        {
            return Json(new
            {
                success = false,
                message = $"Đơn hàng '{maDonHang}' đã được phân công cho Shipper khác."
            });
        }

        if (assignment.TrangThai == DeliveryJourneyState.Delivering)
        {
            return Json(new {
                success = true,
                action = "openUpdateModal",
                maHanhTrinh = assignment.MaHanhTrinh,
                maDonHang,
                tenNguoiNhan = order.TenNguoiNhan,
                soDienThoai = order.SoDienThoaiNguoiNhan,
                diaChi = order.DiaChiNguoiNhan,
                soTienCOD = order.SoTienCOD
            });
        }

        if (assignment.TrangThai == DeliveryJourneyState.Received)
            return Json(new { success = false, message = "Đơn đã nhận. Bấm Bắt đầu đợt giao trước khi cập nhật kết quả." });

        if (DeliveryJourneyState.IsTerminal(assignment.TrangThai))
        {
            return Json(new { success = false, message = $"Đơn hàng '{maDonHang}' đã hoàn thành hành trình với trạng thái: {assignment.TrangThai}." });
        }

        if (!DeliveryJourneyState.IsWaitingForPickup(assignment.TrangThai))
        {
            return Json(new { success = false, message = $"Không thể nhận đơn từ trạng thái '{assignment.TrangThai}'." });
        }

        // 3. Tìm tuyến đang phân công của Shipper
        var storageRecord = await _context.TonKhos
            .Where(t => t.MaDonHang == maDonHang && t.TrangThai == "Trong kho")
            .FirstOrDefaultAsync();

        if (storageRecord == null || string.IsNullOrEmpty(storageRecord.ViTriLuuTru))
        {
            return Json(new { success = false, message = "Không tìm thấy thông tin vị trí lưu trữ (kệ hàng) của đơn hàng này." });
        }

        assignment.DonHang = order;
        var pickupError = await CompletePickupAsync(assignment, shipper, storageRecord);
        if (pickupError != null)
            return Json(new { success = false, message = pickupError });

        return Json(new { 
            success = true, 
            action = "addedToDelivery",
            message = $"Tiếp nhận đơn hàng '{maDonHang}' tại kệ '{storageRecord.ViTriLuuTru}' thành công!" 
        });
    }

    public async Task<IActionResult> UpdateStatus(string id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var currentShipper = await _context.NhanViens
            .FirstOrDefaultAsync(n => n.UserId == userId);

        if (currentShipper == null)
        {
            return Forbid();
        }

        var delivery = await _context.HanhTrinhDonHangs
            .Include(p => p.DonHang)
            .FirstOrDefaultAsync(p => p.MaHanhTrinh == id
                && p.MaNhanVien == currentShipper.MaNhanVien);

        if (delivery == null)
        {
            return NotFound();
        }

        return View(delivery);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(6 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
    public async Task<IActionResult> ConfirmDelivery(
        string maHanhTrinh,
        bool isSuccess,
        string note,
        string viTriHienTai,
        IFormFile? proofImageFile)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var currentShipper = await _context.NhanViens
            .FirstOrDefaultAsync(n => n.UserId == userId);

        if (currentShipper == null)
        {
            return Forbid();
        }

        if (note?.Length > 255 || viTriHienTai?.Length > 255)
        {
            TempData["ErrorMessage"] = "Ghi chú hoặc vị trí hiện tại vượt quá độ dài cho phép.";
            return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
        }

        var proofValidationError = ValidateProofImage(proofImageFile);
        if (proofValidationError != null)
        {
            TempData["ErrorMessage"] = proofValidationError;
            return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
        }

        // Business validation: Failed deliveries MUST have note and a real proof image.
        if (!isSuccess)
        {
            if (string.IsNullOrWhiteSpace(note))
            {
                TempData["ErrorMessage"] = "Lỗi: Bạn phải nhập Lý do khi giao hàng thất bại!";
                return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
            }
            if (proofImageFile == null || proofImageFile.Length == 0)
            {
                TempData["ErrorMessage"] = "Lỗi: Bạn phải cung cấp Ảnh minh chứng thực tế khi giao hàng thất bại!";
                return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
            }
        }

        await using var transaction = await _context.Database.BeginTransactionAsync();
        var completedAt = DateTime.Now;
        var completedStatus = isSuccess ? DeliveryJourneyState.Succeeded : DeliveryJourneyState.Failed;
        var failureReason = isSuccess ? null : note?.Trim();
        var currentLocation = string.IsNullOrWhiteSpace(viTriHienTai) ? "Địa chỉ người nhận" : viTriHienTai.Trim();
        string? proofImage = null;
        if (proofImageFile is { Length: > 0 })
        {
            try
            {
                proofImage = await SaveProofImageAsync(proofImageFile);
            }
            catch (InvalidDataException exception)
            {
                await transaction.RollbackAsync();
                TempData["ErrorMessage"] = exception.Message;
                return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
            }
        }

        // Atomic state transition: only the first request can move Đang giao to a terminal state.
        var affectedRows = await _context.HanhTrinhDonHangs
            .Where(p => p.MaHanhTrinh == maHanhTrinh
                && p.MaNhanVien == currentShipper.MaNhanVien
                && p.TrangThai == DeliveryJourneyState.Delivering
                && p.DotGiaoHang != null && p.DotGiaoHang.TrangThai == DeliveryBatchState.Delivering)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(p => p.TrangThai, completedStatus)
                .SetProperty(p => p.ThoiGianHoanThanh, completedAt)
                .SetProperty(p => p.LyDoThatBai, failureReason)
                .SetProperty(p => p.ViTriHienTai, currentLocation)
                .SetProperty(p => p.HinhAnhThucTe, proofImage)
                .SetProperty(p => p.TrangThaiXuLyThatBai,
                    isSuccess ? null : FailedDeliveryResolutionState.PendingReturn));

        if (affectedRows != 1)
        {
            await transaction.RollbackAsync();
            DeleteProofImage(proofImage);
            TempData["ErrorMessage"] = "Hành trình không tồn tại, không thuộc quyền của bạn hoặc đã được hoàn tất trước đó.";
            return RedirectToAction(nameof(MyDeliveries));
        }

        var assignment = await _context.HanhTrinhDonHangs
            .Include(p => p.DonHang)
            .FirstAsync(p => p.MaHanhTrinh == maHanhTrinh);

        if (assignment.DonHang != null)
        {
            if (!OrderStateMachine.CanTransition(assignment.DonHang.TrangThaiDonHang, completedStatus))
            {
                await transaction.RollbackAsync();
                DeleteProofImage(proofImage);
                TempData["ErrorMessage"] = $"Không thể chuyển đơn từ '{assignment.DonHang.TrangThaiDonHang}' sang '{completedStatus}'.";
                return RedirectToAction(nameof(MyDeliveries));
            }
            OrderStateMachine.EnsureTransition(assignment.DonHang.TrangThaiDonHang, completedStatus);
            assignment.DonHang.TrangThaiDonHang = completedStatus;
            assignment.DonHang.NgayHoanThanh = completedAt;
        }

        // COD is read from the server-owned order record, never from the browser request.
        if (isSuccess && assignment.DonHang?.SoTienCOD > 0)
        {
            var hasCodPayment = await _context.ThanhToans.AnyAsync(t =>
                t.MaDonHang == assignment.MaDonHang
                && (t.PhuongThucThanhToan == "COD" || t.PhuongThucThanhToan == "Tiền mặt (COD)"));

            if (!hasCodPayment)
            {
                var payment = new ThanhToan
                {
                    MaThanhToan = "PAY" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                    MaDonHang = assignment.MaDonHang,
                    MaShipper = assignment.MaNhanVien,
                    SoTienThanhToan = assignment.DonHang.SoTienCOD,
                    PhuongThucThanhToan = "Tiền mặt (COD)",
                    ThoiGianThanhToan = completedAt,
                    TrangThaiThanhToan = CodPaymentState.Collected
                };
                _context.ThanhToans.Add(payment);
            }
        }

        _context.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            MaNhatKy = "LOG" + Guid.NewGuid().ToString("N")[..17].ToUpperInvariant(),
            MaNhanVien = currentShipper.MaNhanVien,
            HanhDong = isSuccess ? "Xác nhận giao hàng thành công" : "Xác nhận giao hàng thất bại",
            DuLieuTacDong = $"Đơn: {assignment.MaDonHang}; Hành trình: {assignment.MaHanhTrinh}",
            ThoiGian = completedAt
        });

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            DeleteProofImage(proofImage);
            throw;
        }
        return RedirectToAction(nameof(MyDeliveries));
    }

    public async Task<IActionResult> DeliveryHistory()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);
        
        if (shipper == null) return NotFound("Shipper profile not found.");

        var history = await _context.HanhTrinhDonHangs
            .Include(p => p.DonHang)
                .ThenInclude(d => d!.KhachHang)
            .Where(p => p.MaNhanVien == shipper.MaNhanVien && (p.TrangThai == DeliveryJourneyState.Succeeded
                || p.TrangThai == DeliveryJourneyState.Failed || p.TrangThai == DeliveryJourneyState.Withdrawn))
            .OrderByDescending(p => p.ThoiGianHoanThanh)
            .ToListAsync();

        return View(history);
    }

    private async Task<string?> CompletePickupAsync(
        HanhTrinhDonHang assignment,
        NhanVien actor,
        TonKho stock)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var batch = await _context.DotGiaoHangs.FirstOrDefaultAsync(d => d.MaDotGiaoHang == assignment.MaDotGiaoHang);
        if (batch == null || batch.TrangThai != DeliveryBatchState.Open)
            return "Đợt không còn nhận đơn; không thể quét nhận thêm sau khi bắt đầu giao.";

        var now = DateTime.Now;
        var batchError = await _deliveryShiftService.ValidatePickupAsync(assignment, now);
        if (batchError != null) return batchError;

        if (!User.IsInRole(RoleNames.Admin))
        {
            var canOperateWarehouse = await _context.PhanCongKhos.AnyAsync(p =>
                p.MaNhanVien == actor.MaNhanVien
                && p.MaKhoHang == stock.MaKhoHang
                && p.TrangThai == "Hoạt động"
                && p.NgayBatDau <= now
                && (p.NgayKetThuc == null || p.NgayKetThuc >= now));
            if (!canOperateWarehouse)
            {
                return "Bạn chỉ được nhận và xuất đơn tại kho đang được phân công.";
            }
        }

        if (assignment.DonHang == null
            || !OrderStateMachine.CanTransition(assignment.DonHang.TrangThaiDonHang, OrderStateMachine.ChoXuatPhat))
        {
            return "Trạng thái đơn hàng không cho phép xuất kho để giao khách.";
        }

        var alreadyExported = await _context.XuatKhos.AnyAsync(x => x.MaHanhTrinh == assignment.MaHanhTrinh);
        if (alreadyExported || stock.TrangThai != "Trong kho")
        {
            await transaction.RollbackAsync();
            return "Đơn hàng đã được xuất kho trước đó.";
        }

        OrderStateMachine.EnsureTransition(assignment.DonHang.TrangThaiDonHang, OrderStateMachine.ChoXuatPhat);
        assignment.DonHang.TrangThaiDonHang = OrderStateMachine.ChoXuatPhat;
        assignment.TrangThai = DeliveryJourneyState.Received;
        assignment.ViTriHienTai = stock.ViTriLuuTru;
        assignment.ThoiGianTiepNhan = DateTime.Now;
        stock.TrangThai = "Đã xuất";
        stock.ThoiGianCapNhat = DateTime.Now;

        _context.XuatKhos.Add(new XuatKho
        {
            MaXuatKho = "XK" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
            MaDonHang = assignment.MaDonHang,
            MaKhoHang = stock.MaKhoHang,
            MaNhanVien = actor.MaNhanVien,
            MaHanhTrinh = assignment.MaHanhTrinh,
            ThoiGianXuat = DateTime.Now,
            SoLuongKienHang = stock.SoLuongKienHang,
            TrangThai = "Đã xuất kho"
        });
        _context.NhatKyHeThongs.Add(new NhatKyHeThong
        {
            MaNhatKy = "LOG" + Guid.NewGuid().ToString("N")[..17].ToUpperInvariant(),
            MaNhanVien = actor.MaNhanVien,
            HanhDong = "Xuất kho giao khách",
            DuLieuTacDong = $"Đơn: {assignment.MaDonHang}; Kho: {stock.MaKhoHang}; Hành trình: {assignment.MaHanhTrinh}",
            ThoiGian = DateTime.Now
        });

        try
        {
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            return "Đơn vừa được xuất kho bởi thao tác khác. Vui lòng tải lại.";
        }
    }

    private static string? ValidateProofImage(IFormFile? file)
    {
        if (file == null || file.Length == 0) return null;
        if (file.Length > MaxProofImageBytes) return "Ảnh minh chứng không được lớn hơn 5 MB.";

        var allowedTypes = new[] { "image/jpeg", "image/png", "image/webp" };
        return allowedTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase)
            ? null
            : "Ảnh minh chứng chỉ chấp nhận JPEG, PNG hoặc WebP.";
    }

    private async Task<string> SaveProofImageAsync(IFormFile file)
    {
        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer);
        var bytes = buffer.ToArray();

        var extension = file.ContentType.ToLowerInvariant() switch
        {
            "image/jpeg" when IsJpeg(bytes) => ".jpg",
            "image/png" when IsPng(bytes) => ".png",
            "image/webp" when IsWebP(bytes) => ".webp",
            _ => throw new InvalidDataException("Nội dung tệp không đúng định dạng ảnh đã khai báo.")
        };

        var relativeDirectory = Path.Combine("uploads", "delivery-proofs");
        var physicalDirectory = Path.Combine(_environment.WebRootPath, relativeDirectory);
        Directory.CreateDirectory(physicalDirectory);
        var fileName = Guid.NewGuid().ToString("N") + extension;
        await System.IO.File.WriteAllBytesAsync(Path.Combine(physicalDirectory, fileName), bytes);
        return "/" + Path.Combine(relativeDirectory, fileName).Replace('\\', '/');
    }

    private void DeleteProofImage(string? relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath)) return;
        var normalized = relativePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(_environment.WebRootPath, normalized));
        var allowedRoot = Path.GetFullPath(Path.Combine(_environment.WebRootPath, "uploads", "delivery-proofs"));
        if (fullPath.StartsWith(allowedRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && System.IO.File.Exists(fullPath))
        {
            System.IO.File.Delete(fullPath);
        }
    }

    private static bool IsJpeg(byte[] bytes) =>
        bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF;

    private static bool IsPng(byte[] bytes) =>
        bytes.Length >= 8
        && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
        && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A;

    private static bool IsWebP(byte[] bytes) =>
        bytes.Length >= 12
        && bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46
        && bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50;
}
