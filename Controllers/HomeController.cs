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

        public HomeController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
        {
            _context = context;
            _userManager = userManager;
        }

        public IActionResult Index()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                if (User.IsInRole(RoleNames.Admin))
                {
                    return RedirectToAction("Index", "Admin");
                }
                else if (User.IsInRole(RoleNames.WarehouseShipper))
                {
                    return RedirectToAction("Index", "Warehouse");
                }
                else if (User.IsInRole(RoleNames.InterWarehouseShipper))
                {
                    return RedirectToAction("Index", "InterWarehouse");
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
            user.FullName = fullName.Trim();
            user.Email = email?.Trim();
            user.PhoneNumber = phoneNumber;
            user.UserName = phoneNumber;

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
                .Include(d => d.HanhTrinhDonHangs)
                .FirstOrDefaultAsync(d => d.MaDonHang == id);

            if (order == null)
            {
                return Json(new { success = false, message = "Mã vận đơn không tồn tại trên hệ thống." });
            }

            var steps = new List<object>();
            
            // Step 1: Đã tiếp nhận yêu cầu
            steps.Add(new {
                title = "Đã tiếp nhận yêu cầu",
                desc = "Hệ thống ghi nhận bưu gửi mới thành công.",
                time = order.ThoiGianTao.ToString("dd/MM/yyyy HH:mm"),
                completed = true
            });

            // Step 2: Nhập kho
            var isAtWarehouse = order.TrangThaiDonHang != OrderStateMachine.MoiTao;
            steps.Add(new {
                title = "Đang xử lý tại kho bãi",
                desc = isAtWarehouse ? "Đã kiểm đếm trọng lượng và đóng gói bưu kiện hoàn tất." : "Đang chờ nhập kho bãi.",
                time = isAtWarehouse ? order.ThoiGianTao.AddMinutes(30).ToString("dd/MM/yyyy HH:mm") : "Đang chờ...",
                completed = isAtWarehouse
            });

            // Step 3: Đang vận chuyển
            var isShipping = order.TrangThaiDonHang == OrderStateMachine.DangGiaoHang
                || order.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong
                || order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai;
            steps.Add(new {
                title = "Đang vận chuyển",
                desc = isShipping ? "Bưu gửi đang được shipper vận chuyển trực tiếp." : "Chờ điều phối vận chuyển.",
                time = isShipping ? order.ThoiGianTao.AddHours(2).ToString("dd/MM/yyyy HH:mm") : "Đang chờ...",
                completed = isShipping
            });

            // Step 4: Hoàn thành
            var isCompleted = order.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong
                || order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai;
            var statusDesc = "Đang giao tới người nhận.";
            if (order.TrangThaiDonHang == OrderStateMachine.GiaoThanhCong) statusDesc = "Người nhận đã xác nhận ký nhận đơn hàng an toàn.";
            else if (order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai) statusDesc = $"Giao hàng thất bại. Lý do: {order.HanhTrinhDonHangs.LastOrDefault()?.LyDoThatBai ?? "Không rõ"}";

            steps.Add(new {
                title = order.TrangThaiDonHang == OrderStateMachine.GiaoThatBai ? "Giao hàng thất bại" : "Giao hàng thành công",
                desc = statusDesc,
                time = isCompleted ? (order.NgayHoanThanh?.ToString("dd/MM/yyyy HH:mm") ?? "Đã hoàn thành") : "Đang đợi...",
                completed = isCompleted
            });

            return Json(new { 
                success = true, 
                maDonHang = order.MaDonHang, 
                trangThai = order.TrangThaiDonHang,
                steps = steps
            });
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
