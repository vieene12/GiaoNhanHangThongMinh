// ============================================================================
// ShipperController.cs — Nghiệp vụ giao hàng dành cho Shipper:
// - Điểm danh check-in/check-out ca, xem Lịch ca & COD, nhận đợt giao, bắt đầu giao hàng.
// - Xác nhận giao thành công / giao thất bại kèm ảnh minh chứng, thu hộ COD thực thu và Lịch sử giao.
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

[Authorize(Roles = RoleNames.Shipper)]
[ActiveOperationalEmployee]
public class ShipperController : Controller
{
    private const long MaxProofImageBytes = 5 * 1024 * 1024;
    private readonly ApplicationDbContext _context;
    private readonly IWebHostEnvironment _environment;
    private readonly DeliveryShiftService _deliveryShiftService;
    private readonly DeliveryHandoverService _handoverService;
    private readonly DeliveryOperationsService _operations;
    private readonly ShipperRouteAdvisorService _routeAdvisor;
    private readonly ShipperInsightsService _insightsService;
    private readonly ShipperShiftGuardService _shiftGuard;

    public ShipperController(
        ApplicationDbContext context,
        IWebHostEnvironment environment,
        DeliveryShiftService deliveryShiftService,
        DeliveryHandoverService handoverService,
        DeliveryOperationsService operations,
        ShipperRouteAdvisorService? routeAdvisor = null,
        ShipperInsightsService? insightsService = null,
        ShipperShiftGuardService? shiftGuard = null)
    {
        _context = context;
        _environment = environment;
        _deliveryShiftService = deliveryShiftService;
        _handoverService = handoverService;
        _operations = operations;
        _routeAdvisor = routeAdvisor ?? new ShipperRouteAdvisorService(context, TimeProvider.System);
        _insightsService = insightsService ?? new ShipperInsightsService(context, TimeProvider.System);
        _shiftGuard = shiftGuard ?? new ShipperShiftGuardService(context, TimeProvider.System);
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);
        
        if (shipper == null) return NotFound("Shipper profile not found.");

        var stats = new
        {
            AssignedCount = await _context.HanhTrinhDonHangs.CountAsync(p => p.MaNhanVien == shipper.MaNhanVien && (p.TrangThai == DeliveryJourneyState.WaitingForExport || p.TrangThai == DeliveryJourneyState.WaitingForPickup || p.TrangThai == DeliveryJourneyState.LegacyWaitingForPickup || p.TrangThai == DeliveryJourneyState.Received)),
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
        ViewBag.CodHeld = await new CodLedgerService(_context).HeldAsync(employee.MaNhanVien);
        ViewBag.ShiftGuard = await _shiftGuard.EvaluateAsync(employee.MaNhanVien);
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

        ViewBag.RoutePlan = await _routeAdvisor.BuildPlanAsync(deliveries);

        return View(deliveries);
    }

    [HttpGet]
    public async Task<IActionResult> Insights(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.AsNoTracking()
            .FirstOrDefaultAsync(n => n.UserId == userId
                && n.ChucVu == RoleNames.Shipper
                && n.TrangThaiLamViec == "Đang làm việc", cancellationToken);
        if (shipper == null) return Forbid();

        var insights = await _insightsService.GetInsightsAsync(shipper.MaNhanVien, shipper.HoTen, cancellationToken);
        return View(insights);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = RoleNames.Shipper)]
    public async Task<IActionResult> StartDeliveryBatch(string maDotGiaoHang)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var employee = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId
            && n.ChucVu == RoleNames.Shipper && n.TrangThaiLamViec == "Đang làm việc");
        if (employee == null) return Forbid();

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await ShipperTaskAccess.LockAsync(_context, employee.MaNhanVien);
        if (await ShipperTaskAccess.HasTransferCustodyAsync(_context, employee.MaNhanVien))
        {
            TempData["ErrorMessage"] = "Bạn còn giữ hàng liên kho; hoàn tất bàn giao trước khi bắt đầu giao khách.";
            return RedirectToAction(nameof(MyDeliveries));
        }
        var batch = await _context.DotGiaoHangs
            .Include(d => d.PhanCongCa).ThenInclude(p => p!.CaLamViec)
            .Include(d => d.HanhTrinhDonHangs).ThenInclude(h => h.DonHang)
            .FirstOrDefaultAsync(d => d.MaDotGiaoHang == maDotGiaoHang
                && d.PhanCongCa!.MaNhanVien == employee.MaNhanVien);
        if (batch == null) return NotFound();
        if (batch.TrangThai == DeliveryBatchState.Delivering) return RedirectToAction(nameof(MyDeliveries));
        var now = DateTime.Now;
        if (!DeliveryBatchState.CanStart(batch)
            || batch.PhanCongCa!.TrangThai != ShiftAssignmentState.Scheduled
            || !DeliveryShiftService.CanReceiveNewTask(batch.PhanCongCa, now)
            || batch.HanhTrinhDonHangs.Any(h => h.MaNhanVien != employee.MaNhanVien))
        {
            TempData["ErrorMessage"] = "Chỉ được bắt đầu trong ca còn hiệu lực, khi đợt có 1–20 đơn và tất cả đơn đã quét nhận.";
            return RedirectToAction(nameof(MyDeliveries));
        }

        decimal totalWeight = 0;
        foreach (var journey in batch.HanhTrinhDonHangs.Where(h => h.TrangThai != DeliveryJourneyState.Withdrawn))
        {
            var sourceExport = await _context.XuatKhos.SingleOrDefaultAsync(x => x.MaHanhTrinh == journey.MaHanhTrinh || x.MaXuatKho == journey.MaXuatKhoNguon);
            var sourceWeight = sourceExport == null ? 0 : await _context.TonKhos.Where(t => t.MaDonHang == journey.MaDonHang && t.MaKhoHang == sourceExport.MaKhoHang).Select(t => t.KhoiLuongThucTe).SingleOrDefaultAsync();
            var pickupError = await _deliveryShiftService.ValidatePickupAsync(journey, now);
            if (sourceWeight <= 0 || pickupError != null)
            {
                TempData["ErrorMessage"] = pickupError ?? "Khối lượng thực tế không hợp lệ.";
                return RedirectToAction(nameof(MyDeliveries));
            }
            totalWeight += sourceWeight;
            var exportExists = await _context.XuatKhos.AnyAsync(x => (x.MaHanhTrinh == journey.MaHanhTrinh || x.MaXuatKho == journey.MaXuatKhoNguon)
                && x.SoLuongKienHang > 0 && x.SoLuongKienHang == journey.SoKienThucNhan);
            var inStock = await _context.TonKhos.AnyAsync(t => t.MaDonHang == journey.MaDonHang && (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock));
            if (!exportExists || inStock || await ShipperTaskAccess.HasBlockingDiscrepancyAsync(_context, journey.MaDonHang))
            {
                TempData["ErrorMessage"] = "Không thể bắt đầu: dữ liệu xuất kho của một hoặc nhiều đơn chưa đồng bộ.";
                return RedirectToAction(nameof(MyDeliveries));
            }
        }
        if (batch.PhanCongCa!.GioiHanKhoiLuong != null && totalWeight > batch.PhanCongCa.GioiHanKhoiLuong)
        {
            TempData["ErrorMessage"] = "Đợt vượt giới hạn khối lượng của ca.";
            return RedirectToAction(nameof(MyDeliveries));
        }
        batch.TrangThai = DeliveryBatchState.Delivering;
        batch.ThoiGianXuatPhat = now;
        foreach (var journey in batch.HanhTrinhDonHangs.Where(h => h.TrangThai != DeliveryJourneyState.Withdrawn))
        {
            OrderStateMachine.EnsureTransition(journey.DonHang!.TrangThaiDonHang, DeliveryTaskKind.Transit(journey));
            journey.DonHang.TrangThaiDonHang = DeliveryTaskKind.Transit(journey);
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
    public async Task<IActionResult> ScanToPickUp(string maHanhTrinh, int? soKienThucNhan)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.SingleAsync(n => n.UserId == userId);
        var error = !ModelState.IsValid || soKienThucNhan is null
            ? "Nhập số kiện đã kiểm đếm thực tế."
            : await _handoverService.ReceiveAsync(maHanhTrinh, shipper.MaNhanVien, soKienThucNhan.Value);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã xác nhận nhận đủ hàng từ Admin.";
        return RedirectToAction(nameof(MyDeliveries));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RefusePickup(string maHanhTrinh, int soKien, string lyDo)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.SingleAsync(n => n.UserId == userId);
        var error = !ModelState.IsValid ? "Số kiện/lý do không hợp lệ." : await _handoverService.RefusePickupAsync(maHanhTrinh, shipper.MaNhanVien, soKien, lyDo);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã báo Admin. Hàng vẫn do kho giữ, bạn chưa nhận trách nhiệm vận chuyển.";
        return RedirectToAction(nameof(MyDeliveries));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ScanOrderCode(string maDonHang, int? soKienThucNhan)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var shipper = await _context.NhanViens.SingleAsync(n => n.UserId == userId);
        var assignment = await _context.HanhTrinhDonHangs.Include(h => h.DonHang)
            .Where(h => h.MaDonHang == maDonHang && h.MaNhanVien == shipper.MaNhanVien)
            .OrderByDescending(h => h.ThoiGianTiepNhan).FirstOrDefaultAsync();
        if (assignment?.DonHang == null)
            return Json(new { success = false, message = "Không tìm thấy nhiệm vụ của bạn cho mã đơn này." });
        var order = assignment.DonHang;
        if (assignment.TrangThai == DeliveryJourneyState.Delivering)
            return Json(new {
                success = true, action = "openUpdateModal", maHanhTrinh = assignment.MaHanhTrinh,
                maDonHang, tenNguoiNhan = DeliveryTaskKind.IsReturn(assignment) ? order.TenNguoiNhanHoan : order.TenNguoiNhan,
                soDienThoai = DeliveryTaskKind.IsReturn(assignment) ? order.SoDienThoaiNhanHoan : order.SoDienThoaiNguoiNhan,
                diaChi = DeliveryTaskKind.IsReturn(assignment) ? order.DiaChiHoanNguoiGui : order.DiaChiNguoiNhan,
                soTienCOD = DeliveryTaskKind.IsReturn(assignment) ? 0 : order.SoTienCOD
            });
        if (assignment.TrangThai == DeliveryJourneyState.WaitingForExport)
            return Json(new { success = false, message = "Chờ Admin xác nhận xuất kho. Shipper không được tự xuất kho." });
        if (!DeliveryJourneyState.IsWaitingForPickup(assignment.TrangThai))
            return Json(new { success = false, message = $"Hành trình đang ở trạng thái '{assignment.TrangThai}'." });
        var export = await _context.XuatKhos.SingleOrDefaultAsync(x => x.MaHanhTrinh == assignment.MaHanhTrinh);
        if (export == null)
            return Json(new { success = false, message = "Chưa có phiếu xuất do Admin xác nhận." });
        if (soKienThucNhan == null)
            return Json(new { success = true, action = "confirmPickup", soKienDuKien = export.SoLuongKienHang });
        var error = !ModelState.IsValid ? "Số kiện không hợp lệ."
            : await _handoverService.ReceiveAsync(assignment.MaHanhTrinh, shipper.MaNhanVien, soKienThucNhan.Value);
        return Json(new { success = error == null, action = "addedToDelivery",
            message = error ?? "Đã xác nhận nhận đủ hàng từ Admin." });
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
        IFormFile? proofImageFile,
        string? nguoiNhanThucTe = null, decimal? codThucThu = null)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var currentShipper = await _context.NhanViens
            .FirstOrDefaultAsync(n => n.UserId == userId);

        if (currentShipper == null)
        {
            return Forbid();
        }

        var target = await _context.HanhTrinhDonHangs.AsNoTracking().SingleOrDefaultAsync(h => h.MaHanhTrinh == maHanhTrinh && h.MaNhanVien == currentShipper.MaNhanVien);
        if (target == null) return Forbid();
        var completedStatus = DeliveryTaskKind.IsReturn(target)
            ? (isSuccess ? DeliveryTaskKind.Returned : DeliveryTaskKind.ReturnFailed)
            : (isSuccess ? DeliveryJourneyState.Succeeded : DeliveryJourneyState.Failed);
        if (target.TrangThai == completedStatus) return RedirectToAction(nameof(MyDeliveries));
        if (isSuccess && (string.IsNullOrWhiteSpace(nguoiNhanThucTe) || nguoiNhanThucTe.Length > 100))
        {
            TempData["ErrorMessage"] = "Cần ghi tên người thực nhận (tối đa 100 ký tự).";
            return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
        }
        var expectedCod = await _context.DonHangs.Where(d => d.MaDonHang == target.MaDonHang).Select(d => d.SoTienCOD).SingleAsync();
        if ((isSuccess && !DeliveryTaskKind.IsReturn(target) && expectedCod > 0 && (codThucThu == null || !CodLedgerService.Money(codThucThu.Value)))
            || ((!isSuccess || DeliveryTaskKind.IsReturn(target) || expectedCod == 0) && codThucThu.GetValueOrDefault() != 0))
        {
            TempData["ErrorMessage"] = "Phải nhập COD thực thu hợp lệ; không mặc định bằng số phải thu. Đơn không COD, giao thất bại hoặc hoàn không thu COD.";
            return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
        }
        if (proofImageFile == null || proofImageFile.Length == 0)
        {
            TempData["ErrorMessage"] = "Cần ảnh minh chứng thực tế cho kết quả giao/hoàn.";
            return RedirectToAction(nameof(UpdateStatus), new { id = maHanhTrinh });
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

        await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await ShipperTaskAccess.LockAsync(_context, currentShipper.MaNhanVien);
        var completedAt = DateTime.Now;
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
                && (!isSuccess || (p.SoKienThucNhan > 0
                    && _context.XuatKhos.Any(x => (x.MaHanhTrinh == p.MaHanhTrinh || x.MaXuatKho == p.MaXuatKhoNguon) && x.SoLuongKienHang == p.SoKienThucNhan)
                    && !_context.TonKhos.Any(t => t.MaDonHang == p.MaDonHang && (t.TrangThai == "Trong kho" || t.TrangThai == WarehouseRules.HoldStock))
                    && !_context.SaiLechBanGiaos.Any(s => s.LenhChuyenKho!.MaDonHang == p.MaDonHang
                        && (s.TrangThai != WarehouseTransferWorkflow.Resolved
                            || (s.ChenhLech < 0 && (s.MaNguoiXuLy == null || s.ThoiGianXuLy == null
                                || s.HuongXuLy == null || s.HuongXuLy.Trim() == ""))))))
                && !_context.TaskHandovers.Any(b => b.MaHanhTrinhNguon == p.MaHanhTrinh && TaskHandoverState.Active.Contains(b.TrangThai))
                && p.DotGiaoHang != null && p.DotGiaoHang.TrangThai == DeliveryBatchState.Delivering)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(p => p.TrangThai, completedStatus)
                .SetProperty(p => p.ThoiGianHoanThanh, completedAt)
                .SetProperty(p => p.LyDoThatBai, failureReason)
                .SetProperty(p => p.ViTriHienTai, currentLocation)
                .SetProperty(p => p.HinhAnhThucTe, proofImage)
                .SetProperty(p => p.NguoiNhanThucTe, isSuccess ? nguoiNhanThucTe!.Trim() : null)
                .SetProperty(p => p.TrangThaiXuLyThatBai,
                    isSuccess ? null : FailedDeliveryResolutionState.PendingReturn));

        if (affectedRows != 1)
        {
            await transaction.RollbackAsync();
            DeleteProofImage(proofImage);
            TempData["ErrorMessage"] = "Hành trình không hợp lệ, đã hoàn tất hoặc chưa đối chiếu đủ kiện/sai lệch. Liên hệ Admin kiểm tra.";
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
            if (!DeliveryTaskKind.IsReturn(assignment))
            {
                assignment.DonHang.GioiHanLanGiao ??= _operations.Policy.MaxCustomerAttempts;
                assignment.DonHang.SoLanGiaoKhach = Math.Max(assignment.DonHang.SoLanGiaoKhach, assignment.LanGiao ?? assignment.DonHang.SoLanGiaoKhach + 1);
            }
        }

        await CodLedgerService.LockAsync(_context);
        // Expected money is server-owned; the actual collection must be explicitly declared.
        if (isSuccess && !DeliveryTaskKind.IsReturn(assignment) && assignment.DonHang?.SoTienCOD > 0)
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
                    SoTienThanhToan = codThucThu!.Value,
                    CodExpected = assignment.DonHang.SoTienCOD, CodCollected = codThucThu.Value, CodJourneyId = assignment.MaHanhTrinh,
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
        if (TempData != null)
        {
            TempData["SuccessMessage"] = isSuccess
                ? $"Đã xác nhận giao hàng thành công cho đơn {assignment.MaDonHang}."
                : $"Đã ghi nhận kết quả giao thất bại cho đơn {assignment.MaDonHang}.";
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
                || p.TrangThai == DeliveryJourneyState.Failed || p.TrangThai == DeliveryJourneyState.Withdrawn
                || p.TrangThai == DeliveryJourneyState.ReturnedToWarehouse || p.TrangThai == DeliveryJourneyState.HandedOver
                || p.TrangThai == DeliveryTaskKind.Returned || p.TrangThai == DeliveryTaskKind.ReturnFailed))
            .OrderByDescending(p => p.ThoiGianHoanThanh)
            .ToListAsync();

        return View(history);
    }

    public async Task<IActionResult> Operations()
    {
        var employee = await _context.NhanViens.SingleOrDefaultAsync(n => n.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier));
        if (employee == null) return Forbid();
        ViewBag.Shifts = await _context.PhanCongCas.AsNoTracking().Include(p => p.CaLamViec).Include(p => p.DotGiaoHangs)
            .Where(p => p.MaNhanVien == employee.MaNhanVien).OrderByDescending(p => p.NgayLam).Take(200).ToListAsync();
        ViewBag.Tasks = await _context.HanhTrinhDonHangs.AsNoTracking().Include(h => h.DonHang).Where(h => h.MaNhanVien == employee.MaNhanVien
            && (DeliveryJourneyState.ActiveStates.Contains(h.TrangThai) || ((h.TrangThai == DeliveryJourneyState.Failed || h.TrangThai == DeliveryTaskKind.ReturnFailed)
                && h.TrangThaiXuLyThatBai != FailedDeliveryResolutionState.Returned))).ToListAsync();
        ViewBag.EmployeeId = employee.MaNhanVien;
        ViewBag.ShiftGuard = await _shiftGuard.EvaluateAsync(employee.MaNhanVien);
        return View(await _context.TaskHandovers.AsNoTracking().Include(b => b.HanhTrinhNguon).ThenInclude(h => h!.DonHang)
            .Where(b => b.MaShipperGiao == employee.MaNhanVien || b.MaShipperNhan == employee.MaNhanVien)
            .OrderByDescending(b => b.ThoiGianTao).Take(200).ToListAsync());
    }

    private Task<string?> CurrentShipperIdAsync() => _context.NhanViens.Where(n => n.UserId == User.FindFirstValue(ClaimTypes.NameIdentifier))
        .Select(n => n.MaNhanVien).FirstOrDefaultAsync();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(string maPhanCongCa)
    {
        var employee = await CurrentShipperIdAsync(); if (employee == null) return Forbid();
        var error = await _operations.CheckInAsync(maPhanCongCa, employee);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã check-in, lưu thời gian thực tế.";
        return RedirectToAction(nameof(Operations));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckOut(string maPhanCongCa)
    {
        var employee = await CurrentShipperIdAsync(); if (employee == null) return Forbid();
        var error = await _operations.CheckOutAsync(maPhanCongCa, employee);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã check-out, chờ Admin đối chiếu và chốt ca.";
        return RedirectToAction(nameof(Operations));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RequestWarehouseReturn(string maHanhTrinh, string lyDo)
    {
        var employee = await CurrentShipperIdAsync(); if (employee == null) return Forbid();
        var error = !ModelState.IsValid ? "Lý do không hợp lệ." : await _operations.RequestWarehouseReturnAsync(maHanhTrinh, employee, lyDo);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã yêu cầu bàn giao kho. Bạn vẫn chịu trách nhiệm đến khi Admin nhận.";
        return RedirectToAction(nameof(Operations));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SendTaskHandover(string maBanGiao)
    {
        var employee = await CurrentShipperIdAsync(); if (employee == null) return Forbid();
        var error = await _operations.SendHandoverAsync(maBanGiao, employee);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Chờ người nhận kiểm đếm. Bạn chưa được giải phóng trách nhiệm giữ hàng.";
        return RedirectToAction(nameof(Operations));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReceiveTaskHandover(string maBanGiao, int soKien)
    {
        var employee = await CurrentShipperIdAsync(); if (employee == null) return Forbid();
        var error = !ModelState.IsValid ? "Số kiện không hợp lệ." : await _operations.ReceiveFieldHandoverAsync(maBanGiao, employee, soKien);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? "Đã nhận đủ kiện; trách nhiệm và nhiệm vụ đã chuyển cho bạn.";
        return RedirectToAction(nameof(Operations));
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
