// ============================================================================
// CustomerController.cs — Cổng khách hàng (Customer Portal):
// - Tổng quan, Tạo đơn hàng mới (chuẩn hóa địa chỉ, tính cước, kiểm tra COD), Danh sách đơn,
//   Theo dõi hành trình, In nhãn vận đơn, Xác nhận/từ chối phí tăng, Thống kê cá nhân & AI gợi ý.
// ============================================================================

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using System.Security.Claims;

namespace SDMS.Controllers;

[Authorize(Roles = "Customer")]
public class CustomerController : Controller
{
    private readonly ApplicationDbContext _context;
    private readonly SmartEtaService? _smartEta;
    private readonly SmartFeeAdvisorService? _feeAdvisor;
    private readonly CustomerInsightsService? _insights;

    public CustomerController(
        ApplicationDbContext context,
        SmartEtaService? smartEta = null,
        SmartFeeAdvisorService? feeAdvisor = null,
        CustomerInsightsService? insights = null)
    {
        _context = context;
        _smartEta = smartEta;
        _feeAdvisor = feeAdvisor;
        _insights = insights;
    }

    public async Task<IActionResult> Index()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var khachHang = await _context.KhachHangs.FirstOrDefaultAsync(k => k.UserId == userId);

        if (khachHang == null)
        {
            return Problem(
                "Tài khoản Customer chưa có hồ sơ khách hàng. Vui lòng liên hệ Admin để đồng bộ hồ sơ.",
                statusCode: StatusCodes.Status409Conflict);
        }
        else if (khachHang.HoTen != null && khachHang.HoTen.Contains("@"))
        {
            var user = await _context.Users.FindAsync(userId);
            if (user != null && !string.IsNullOrEmpty(user.FullName))
            {
                khachHang.HoTen = user.FullName;
                _context.Update(khachHang);
                await _context.SaveChangesAsync();
            }
        }

        var orders = await _context.DonHangs
            .Include(d => d.ChiTietDonHangs)
                .ThenInclude(c => c.HangHoa)
            .Where(d => d.MaKhachHang == khachHang.MaKhachHang)
            .OrderByDescending(d => d.ThoiGianTao)
            .ToListAsync();

        return View(orders);
    }

    public async Task<IActionResult> Orders()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var orders = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Where(d => d.KhachHang != null && d.KhachHang.UserId == userId)
            .OrderByDescending(d => d.ThoiGianTao)
            .ToListAsync();
        if (_smartEta != null)
            ViewBag.SmartEtas = await _smartEta.EstimateForOrdersAsync(orders);
        if (_insights != null)
            ViewBag.DeliveryRisks = await _insights.EvaluateRisksForOrdersAsync(orders);
        return View(orders);
    }

    [HttpGet]
    public async Task<IActionResult> Insights(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var khachHang = await _context.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(k => k.UserId == userId, cancellationToken);
        if (khachHang == null) return Forbid();

        var service = _insights ?? new CustomerInsightsService(_context, TimeProvider.System);
        var dto = await service.GetInsightsAsync(khachHang.MaKhachHang, khachHang.HoTen, cancellationToken);
        return View(dto);
    }

    [HttpGet]
    public async Task<IActionResult> FeeAdvice(
        decimal declaredWeightKg,
        string? receiverAddress,
        CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var khachHang = await _context.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(k => k.UserId == userId, cancellationToken);
        if (khachHang == null) return Forbid();

        var advisor = _feeAdvisor ?? new SmartFeeAdvisorService(_context);
        var advice = await advisor.AdviseAsync(
            khachHang.MaKhachHang,
            khachHang.DiaChi,
            receiverAddress,
            declaredWeightKg,
            cancellationToken);
        return Json(advice);
    }

    [HttpGet]
    public IActionResult ParseAddress(string? rawAddress)
    {
        return Json(SmartAddressParserService.Parse(rawAddress));
    }

    public async Task<IActionResult> Finance([FromServices] CodLedgerService ledger)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        ViewBag.PendingFees = await _context.DonHangs.AsNoTracking().CountAsync(d => d.KhachHang!.UserId == userId
            && d.TrangThaiXacNhanPhi == WarehouseRules.AwaitingApproval);
        var balances = (await ledger.Accounts().AsNoTrackingWithIdentityResolution()
            .Where(p => p.DonHang!.KhachHang!.UserId == userId).ToListAsync()).Select(CodLedgerService.Balance).ToList();
        ViewBag.CodCollected = balances.Where(b => b.Known).Sum(b => b.Collected);
        ViewBag.CodPayable = balances.Sum(b => b.Payable);
        ViewBag.CodPaid = balances.Sum(b => b.Paid);
        return View();
    }

    public async Task<IActionResult> Fees()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return View(await _context.DonHangs.AsNoTracking().Where(d => d.KhachHang!.UserId == userId
            && d.PhiTamTinh != null).OrderByDescending(d => d.ThoiGianTao).ToListAsync());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmFee(string id, int revision, bool accept, [FromServices] WarehouseInspectionService inspections)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var error = !ModelState.IsValid ? "Yêu cầu xác nhận phí không hợp lệ." : await inspections.DecideFeeAsync(id, userId, revision, accept);
        TempData[error == null ? "SuccessMessage" : "ErrorMessage"] = error ?? (accept ? "Đã chấp thuận phí vận chuyển." : "Đã từ chối phí; hàng được giữ tại kho chờ người gửi nhận lại.");
        return RedirectToAction(nameof(Fees));
    }

    public async Task<IActionResult> CreateOrder()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var senderAddress = await _context.KhachHangs
            .Where(k => k.UserId == userId).Select(k => k.DiaChi).FirstOrDefaultAsync()
            ?? "TP. Hồ Chí Minh";
        ViewBag.SenderAddress = senderAddress;
        ViewBag.SenderProvince = ShippingFeeService.ExtractProvinceFromAddress(senderAddress);
        ViewBag.HangHoas = await _context.HangHoas.ToListAsync();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateOrder(
        [Bind("TenNguoiNhan,SoDienThoaiNguoiNhan,DiaChiNguoiNhan,AddressType,ProvinceCode,ProvinceName,DistrictCode,DistrictName,WardCode,WardName,AddressDetail,DeliveryNote,SoTienCOD,HinhThucThanhToan")] DonHang order,
        List<ManualItemInput>? manualItems)
    {
        var invalidCodBinding = ModelState.Any(field =>
            (field.Key.Equals(nameof(DonHang.SoTienCOD), StringComparison.OrdinalIgnoreCase)
                || field.Key.EndsWith("." + nameof(DonHang.SoTienCOD), StringComparison.OrdinalIgnoreCase))
            && field.Value?.Errors.Count > 0);
        if (invalidCodBinding || !CodLedgerService.Money(order.SoTienCOD))
        {
            return BadRequest("COD phải từ 0 đến 1.000.000.000 đồng và tối đa 2 chữ số thập phân; vui lòng nhập lại, hệ thống không tự làm tròn.");
        }

        var validItems = manualItems?
            .Where(item => !string.IsNullOrWhiteSpace(item.TenHangHoa))
            .ToList() ?? new List<ManualItemInput>();
        if (validItems.Count == 0 || validItems.Count > 100)
        {
            return BadRequest("Đơn hàng phải có từ 1 đến 100 mặt hàng.");
        }

        if (validItems.Any(item => item.TenHangHoa.Trim().Length > 100
            || item.KhoiLuong <= 0
            || item.KhoiLuong > 10_000m
            || decimal.Round(item.KhoiLuong, 2) != item.KhoiLuong
            || item.SoLuong <= 0
            || item.SoLuong > 10_000))
        {
            return BadRequest("Tên, khối lượng hoặc số lượng hàng hóa không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(order.TenNguoiNhan)
            || string.IsNullOrWhiteSpace(order.SoDienThoaiNguoiNhan)
            || string.IsNullOrWhiteSpace(order.DiaChiNguoiNhan)
            || string.IsNullOrWhiteSpace(order.AddressDetail))
        {
            return BadRequest("Thông tin người nhận và địa chỉ giao hàng chưa đầy đủ.");
        }

        if (order.TenNguoiNhan.Trim().Length > 100
            || order.SoDienThoaiNguoiNhan.Trim().Length > 15
            || order.DiaChiNguoiNhan.Trim().Length > 255
            || order.AddressDetail.Trim().Length > 255
            || order.DeliveryNote?.Length > 500)
        {
            return BadRequest("Thông tin người nhận hoặc địa chỉ vượt quá độ dài cho phép.");
        }

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userId == null) return Challenge();
        var khachHang = await _context.KhachHangs.FirstOrDefaultAsync(k => k.UserId == userId);

        if (khachHang == null)
        {
            return Problem(
                "Tài khoản Customer chưa có hồ sơ khách hàng. Vui lòng liên hệ Admin để đồng bộ hồ sơ.",
                statusCode: StatusCodes.Status409Conflict);
        }
        else if (khachHang.HoTen != null && khachHang.HoTen.Contains("@"))
        {
            var user = await _context.Users.FindAsync(userId);
            if (user != null && !string.IsNullOrEmpty(user.FullName))
            {
                khachHang.HoTen = user.FullName;
                _context.Update(khachHang);
                await _context.SaveChangesAsync();
            }
        }

        order.MaDonHang = "DH" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
        order.MaKhachHang = khachHang.MaKhachHang;
        order.ThoiGianTao = DateTime.Now;
        order.TrangThaiDonHang = OrderStateMachine.MoiTao;
        order.TongKhoiLuong = validItems.Sum(item => item.KhoiLuong * item.SoLuong);
        if (order.TongKhoiLuong <= 0 || order.TongKhoiLuong > 99_999_999.99m)
        {
            return BadRequest("Tổng khối lượng đơn hàng vượt quá giới hạn cho phép.");
        }

        order.TenNguoiNhan = order.TenNguoiNhan.Trim();
        order.SoDienThoaiNguoiNhan = order.SoDienThoaiNguoiNhan.Trim();
        order.DiaChiNguoiNhan = order.DiaChiNguoiNhan.Trim();
        order.AddressDetail = order.AddressDetail.Trim();
        order.DeliveryNote = order.DeliveryNote?.Trim();
        
        string senderAddress = khachHang?.DiaChi ?? "TP. Hồ Chí Minh";
        string receiverAddress = order.DiaChiNguoiNhan ?? "TP. Hồ Chí Minh";
        order.PhiGiaoHang = ShippingFeeService.Calculate(senderAddress, receiverAddress, order.TongKhoiLuong);
        order.KhoiLuongKhaiBao = order.TongKhoiLuong;
        order.PhiTamTinh = order.PhiGiaoHang;
        order.TrangThaiXacNhanPhi = WarehouseRules.AwaitingInspection;

        await using var transaction = await _context.Database.BeginTransactionAsync();
        _context.DonHangs.Add(order);

        if (validItems.Count > 0)
        {
            // Ensure default custom category "KHAC" exists
            var nhomHangKhac = await _context.NhomHangs.FirstOrDefaultAsync(n => n.MaNhomHang == "KHAC");
            if (nhomHangKhac == null)
            {
                nhomHangKhac = new NhomHang
                {
                    MaNhomHang = "KHAC",
                    TenNhomHang = "Hàng hóa khác",
                    MoTa = "Khách hàng tự nhập"
                };
                _context.NhomHangs.Add(nhomHangKhac);
                await _context.SaveChangesAsync();
            }

            foreach (var item in validItems)
            {
                // Create a unique database product record for this item
                var hangHoa = new HangHoa
                {
                    MaHangHoa = "HH" + Guid.NewGuid().ToString("N").Substring(0, 18).ToUpper(),
                    MaNhomHang = "KHAC",
                    TenHangHoa = item.TenHangHoa.Trim(),
                    KhoiLuong = item.KhoiLuong,
                    DonViTinh = "Cái",
                    MoTaChiTiet = $"Tự nhập từ đơn hàng {order.MaDonHang}"
                };
                _context.HangHoas.Add(hangHoa);

                // Link the product to this order
                var detail = new ChiTietDonHang
                {
                    MaDonHang = order.MaDonHang,
                    MaHangHoa = hangHoa.MaHangHoa,
                    SoLuong = item.SoLuong > 0 ? item.SoLuong : 1,
                    TinhTrangHangHoa = "Mới"
                };
                _context.ChiTietDonHangs.Add(detail);
            }
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        if (TempData != null)
        {
            TempData["Success"] = $"Tạo đơn hàng {order.MaDonHang} thành công!";
        }
        return RedirectToAction(nameof(Orders));
    }

    public async Task<IActionResult> Track(string id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var order = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Include(d => d.ChiTietDonHangs)
                .ThenInclude(c => c.HangHoa)
            .Include(d => d.NhapKhos)
                .ThenInclude(n => n.KhoHang)
            .Include(d => d.NhapKhos)
                .ThenInclude(n => n.NhanVien)
            .Include(d => d.HanhTrinhDonHangs)
                .ThenInclude(h => h.NhanVien)
            .FirstOrDefaultAsync(d => d.MaDonHang == id
                && d.KhachHang != null
                && d.KhachHang.UserId == userId);

        if (order == null) return NotFound();

        return View(order);
    }

    public async Task<IActionResult> PrintLabel(string id)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var order = await _context.DonHangs
            .Include(d => d.KhachHang)
            .Include(d => d.ChiTietDonHangs)
                .ThenInclude(c => c.HangHoa)
            .FirstOrDefaultAsync(d => d.MaDonHang == id
                && d.KhachHang != null
                && d.KhachHang.UserId == userId);

        if (order == null) return NotFound();

        return View(order);
    }

}

public class ManualItemInput
{
    public string TenHangHoa { get; set; } = string.Empty;
    public decimal KhoiLuong { get; set; } // in kg
    public int SoLuong { get; set; }
}
