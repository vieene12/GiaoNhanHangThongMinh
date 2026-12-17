using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using SDMS.Models;

namespace SDMS.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly ILogger<RegisterModel> _logger;
        private readonly SDMS.Data.ApplicationDbContext _context;

        public RegisterModel(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            ILogger<RegisterModel> logger,
            SDMS.Data.ApplicationDbContext context)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _logger = logger;
            _context = context;
        }

        [BindProperty]
        public InputModel Input { get; set; } = new();

        public string? ReturnUrl { get; set; }

        public IList<AuthenticationScheme> ExternalLogins { get; set; } = new List<AuthenticationScheme>();

        public class InputModel
        {
            [Required(ErrorMessage = "Vui lòng nhập họ và tên")]
            [Display(Name = "Họ và Tên")]
            public string FullName { get; set; } = string.Empty;

            [Required(ErrorMessage = "Vui lòng nhập Số điện thoại")]
            [Phone(ErrorMessage = "Số điện thoại không đúng định dạng")]
            [Display(Name = "Số điện thoại")]
            public string PhoneNumber { get; set; } = string.Empty;

            [Required(ErrorMessage = "Vui lòng nhập mật khẩu")]
            [StringLength(100, ErrorMessage = "{0} phải dài ít nhất {2} và tối đa {1} ký tự.", MinimumLength = 8)]
            [DataType(DataType.Password)]
            [Display(Name = "Mật khẩu")]
            public string Password { get; set; } = string.Empty;

            [DataType(DataType.Password)]
            [Display(Name = "Xác nhận mật khẩu")]
            [Compare("Password", ErrorMessage = "Mật khẩu xác nhận không khớp.")]
            public string ConfirmPassword { get; set; } = string.Empty;
        }

        public async Task OnGetAsync(string? returnUrl = null)
        {
            ReturnUrl = returnUrl;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        }

        public async Task<IActionResult> OnPostAsync(string? returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
            if (ModelState.IsValid)
            {
                // Validate phone number uniqueness across both NhanVien and KhachHang tables
                var phoneExists = await _context.NhanViens.AnyAsync(n => n.SoDienThoai == Input.PhoneNumber) ||
                                  await _context.KhachHangs.AnyAsync(k => k.SoDienThoai == Input.PhoneNumber);
                if (phoneExists)
                {
                    ModelState.AddModelError(string.Empty, "Số điện thoại này đã được đăng ký sử dụng trong hệ thống.");
                    return Page();
                }

                await using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var user = new ApplicationUser { UserName = Input.PhoneNumber, FullName = Input.FullName, PhoneNumber = Input.PhoneNumber };
                    var result = await _userManager.CreateAsync(user, Input.Password);
                    if (!result.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        foreach (var error in result.Errors)
                        {
                            ModelState.AddModelError(string.Empty, error.Description);
                        }
                        return Page();
                    }

                    _logger.LogInformation("User created a new account with password.");

                    // Assign Customer role by default
                    var roleResult = await _userManager.AddToRoleAsync(user, "Customer");
                    if (!roleResult.Succeeded)
                    {
                        await transaction.RollbackAsync();
                        foreach (var error in roleResult.Errors)
                        {
                            ModelState.AddModelError(string.Empty, error.Description);
                        }
                        return Page();
                    }

                    // Create Customer profile in KhachHang table
                    var khachHang = new KhachHang
                    {
                        MaKhachHang = "KH" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant(),
                        HoTen = Input.FullName,
                        SoDienThoai = Input.PhoneNumber,
                        UserId = user.Id
                    };
                    _context.KhachHangs.Add(khachHang);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    await _signInManager.SignInAsync(user, isPersistent: false);
                    TempData["Success"] = "Đăng ký tài khoản thành công! Chào mừng bạn đến với SmartDelivery.";
                    return LocalRedirect(returnUrl);
                }
                catch (DbUpdateException exception)
                {
                    await transaction.RollbackAsync();
                    _logger.LogWarning(exception, "Không thể tạo hồ sơ khách hàng do dữ liệu bị trùng hoặc không hợp lệ.");
                    ModelState.AddModelError(string.Empty, "Không thể tạo tài khoản. Số điện thoại có thể vừa được đăng ký bởi tài khoản khác.");
                }
            }

            return Page();
        }
    }
}
