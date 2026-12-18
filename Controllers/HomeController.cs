// ============================================================================
// HomeController.cs — Điều hướng trang chủ (Landing Page), tra cứu vận đơn công khai,
// trang Hồ sơ cá nhân (Profile), Chính sách bảo mật và trang báo lỗi.
// ============================================================================

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using System.Diagnostics;

namespace SDMS.Controllers
{
    public class HomeController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser>? _signInManager;

        public HomeController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser>? signInManager = null)
        {
            _context = context;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        public IActionResult Index()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole(RoleNames.Admin))
                {
                    return RedirectToAction("Index", "Admin");
                }
                else if (User.IsInRole(RoleNames.Shipper))
                {
                    return RedirectToAction("Index", "Shipper");
                }
                else if (User.IsInRole(RoleNames.Customer))
                {
                    return RedirectToAction("Index", "Customer");
                }
            }
            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        public IActionResult Pricing(string tab)
        {
            ViewBag.ActiveTab = tab ?? "hcm-hn";
            return View();
        }

        [Authorize]
        public async Task<IActionResult> Profile()
        {
            var userId = _userManager.GetUserId(User);
            if (userId == null) return Challenge();
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            var customer = await _context.KhachHangs.FirstOrDefaultAsync(k => k.UserId == userId);
            var staff = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);

            ViewBag.Customer = customer;
            ViewBag.Staff = staff;

            return View(user);
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateProfile(string fullName, string email, string phoneNumber, string address, string birthDate, string taxId)
        {
            var userId = _userManager.GetUserId(User);
            if (userId == null) return Challenge();
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(phoneNumber))
            {
                TempData["Error"] = "Họ tên và số điện thoại không được để trống.";
                return RedirectToAction(nameof(Profile));
            }

            phoneNumber = phoneNumber.Trim();
            var phoneExists = await _context.KhachHangs
                    .AnyAsync(k => k.UserId != userId && k.SoDienThoai == phoneNumber)
                || await _context.NhanViens
                    .AnyAsync(n => n.UserId != userId && n.SoDienThoai == phoneNumber);
            if (phoneExists)
            {
                TempData["Error"] = "Số điện thoại đã được tài khoản khác sử dụng.";
                return RedirectToAction(nameof(Profile));
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();
            var previousPhone = user.PhoneNumber;
            user.FullName = fullName.Trim();
            user.Email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
            user.PhoneNumber = phoneNumber;
            user.Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();
            if (string.IsNullOrWhiteSpace(user.UserName) || string.Equals(user.UserName, previousPhone, StringComparison.Ordinal))
            {
                user.UserName = phoneNumber;
            }

            var result = await _userManager.UpdateAsync(user);
            if (result.Succeeded)
            {
                // Also update customer profile if exists
                var customer = await _context.KhachHangs.FirstOrDefaultAsync(k => k.UserId == userId);
                if (customer != null)
                {
                    customer.HoTen = fullName.Trim();
                    customer.SoDienThoai = phoneNumber;
                    customer.Email = email?.Trim();
                    customer.DiaChi = address?.Trim();
                }

                // Also update staff profile if exists
                var staff = await _context.NhanViens.FirstOrDefaultAsync(n => n.UserId == userId);
                if (staff != null)
                {
                    staff.HoTen = fullName.Trim();
                    staff.SoDienThoai = phoneNumber;
                    staff.Email = email?.Trim();
                    staff.DiaChi = address?.Trim();
                    if (DateTime.TryParse(birthDate, out DateTime dob))
                    {
                        staff.NgaySinh = dob;
                    }
                }

                try
                {
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                    if (_signInManager != null)
                    {
                        await _signInManager.RefreshSignInAsync(user);
                    }
                    TempData["Success"] = "Cập nhật thông tin cấu hình tài khoản thành công!";
                }
                catch (DbUpdateException)
                {
                    await transaction.RollbackAsync();
                    TempData["Error"] = "Không thể cập nhật hồ sơ vì số điện thoại hoặc email bị trùng.";
                }
            }
            else
            {
                await transaction.RollbackAsync();
                TempData["Error"] = string.Join(", ", result.Errors.Select(e => e.Description));
            }

            return RedirectToAction(nameof(Profile));
        }

        [HttpGet]
        public async Task<IActionResult> GetTrackingStatus(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return Json(new { success = false, message = "Vui lòng nhập mã vận đơn." });
            }

            var order = await _context.DonHangs
                .AsNoTracking()
                .Include(d => d.NhapKhos)
                .Include(d => d.HanhTrinhDonHangs)
                .FirstOrDefaultAsync(d => d.MaDonHang == id);

            if (order == null)
            {
                return Json(new { success = false, message = "Mã vận đơn không tồn tại trên hệ thống." });
            }

            return Json(new { 
                success = true, 
                maDonHang = order.MaDonHang, 
                trangThai = order.TrangThaiDonHang,
                steps = OrderTracking.CreateSteps(order)
            });
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
