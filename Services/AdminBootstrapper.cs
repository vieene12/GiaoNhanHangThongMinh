// ============================================================================
// AdminBootstrapper.cs — Công cụ CLI (--bootstrap-admin) khởi tạo tài khoản Admin đầu tiên an toàn.
// ============================================================================

using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;

namespace SDMS.Services;

public sealed class AdminBootstrapper
{
    private const string AdminRole = RoleNames.Admin;
    private static readonly Regex EmployeeIdPattern = new("^[A-Za-z0-9_-]{3,20}$", RegexOptions.Compiled);
    private static readonly Regex PhonePattern = new("^[0-9]{10,15}$", RegexOptions.Compiled);

    private readonly ApplicationDbContext _context;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;

    public AdminBootstrapper(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager,
        RoleManager<IdentityRole> roleManager)
    {
        _context = context;
        _userManager = userManager;
        _roleManager = roleManager;
    }

    public static void PrintHelp()
    {
        Console.WriteLine("Tạo tài khoản Admin đầu tiên cho SDMS local");
        Console.WriteLine();
        Console.WriteLine("Cách dùng:");
        Console.WriteLine("  dotnet run -- --bootstrap-admin");
        Console.WriteLine();
        Console.WriteLine("Lệnh chỉ chạy tương tác trong console, không nhận mật khẩu qua tham số");
        Console.WriteLine("và sẽ từ chối nếu hệ thống đã có tài khoản hoặc hồ sơ Admin.");
    }

    public async Task<int> RunInteractiveAsync(CancellationToken cancellationToken = default)
    {
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Không thể bootstrap Admin khi input console bị chuyển hướng.");
            return 2;
        }

        if (await AdminAlreadyExistsAsync(cancellationToken))
        {
            Console.Error.WriteLine("Hệ thống đã có Admin. Lệnh bootstrap đã bị từ chối.");
            return 3;
        }

        Console.WriteLine("=== SDMS - Bootstrap Admin đầu tiên ===");
        Console.WriteLine("Dữ liệu sẽ chỉ được lưu sau khi tất cả kiểm tra đều thành công.");
        Console.WriteLine();

        var employeeId = ReadRequired("Mã nhân viên (3-20 ký tự A-Z, 0-9, _ hoặc -): ");
        var fullName = ReadRequired("Họ và tên: ");
        var phoneNumber = ReadRequired("Số điện thoại đăng nhập (10-15 chữ số): ");
        var email = ReadRequired("Email: ");
        var password = ReadPassword("Mật khẩu: ");
        var passwordConfirmation = ReadPassword("Nhập lại mật khẩu: ");

        var validationErrors = ValidateInput(employeeId, fullName, phoneNumber, email, password, passwordConfirmation);
        if (validationErrors.Count > 0)
        {
            Console.Error.WriteLine("Không thể tạo Admin:");
            foreach (var error in validationErrors)
            {
                Console.Error.WriteLine($"- {error}");
            }

            return 4;
        }

        if (await _context.NhanViens.AnyAsync(
                n => n.MaNhanVien == employeeId || n.SoDienThoai == phoneNumber || n.Email == email,
                cancellationToken)
            || await _context.KhachHangs.AnyAsync(
                k => k.SoDienThoai == phoneNumber || k.Email == email,
                cancellationToken)
            || await _userManager.FindByNameAsync(phoneNumber) != null
            || await _userManager.FindByEmailAsync(email) != null)
        {
            Console.Error.WriteLine("Mã nhân viên, số điện thoại hoặc email đã tồn tại.");
            return 5;
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);
        try
        {
            // Re-check inside the transaction to prevent two concurrent bootstrap attempts.
            if (await AdminAlreadyExistsAsync(cancellationToken))
            {
                Console.Error.WriteLine("Admin đã được tạo bởi một tiến trình khác.");
                await transaction.RollbackAsync(cancellationToken);
                return 3;
            }

            if (!await _roleManager.RoleExistsAsync(AdminRole))
            {
                var createRoleResult = await _roleManager.CreateAsync(new IdentityRole(AdminRole));
                if (!createRoleResult.Succeeded)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    WriteIdentityErrors(createRoleResult.Errors);
                    return 7;
                }
            }

            var user = new ApplicationUser
            {
                UserName = phoneNumber,
                PhoneNumber = phoneNumber,
                PhoneNumberConfirmed = true,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                LockoutEnabled = true
            };

            var createResult = await _userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                WriteIdentityErrors(createResult.Errors);
                return 6;
            }

            var roleResult = await _userManager.AddToRoleAsync(user, AdminRole);
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                WriteIdentityErrors(roleResult.Errors);
                return 7;
            }

            var staff = new NhanVien
            {
                MaNhanVien = employeeId,
                HoTen = fullName,
                ChucVu = AdminRole,
                SoDienThoai = phoneNumber,
                Email = email,
                UserId = user.Id,
                TrangThaiLamViec = "Đang làm việc",
                NgaySinh = new DateTime(1990, 1, 1)
            };

            _context.NhanViens.Add(staff);
            _context.NhatKyHeThongs.Add(new NhatKyHeThong
            {
                MaNhatKy = $"NK{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                MaNhanVien = employeeId,
                HanhDong = "Bootstrap Admin đầu tiên",
                DuLieuTacDong = employeeId,
                ThoiGian = DateTime.Now
            });

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            Console.WriteLine();
            Console.WriteLine("Tạo Admin thành công.");
            Console.WriteLine($"Đăng nhập bằng mã nhân viên '{employeeId}', số điện thoại hoặc email.");
            return 0;
        }
        catch (Exception exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            Console.Error.WriteLine($"Không thể tạo Admin: {exception.Message}");
            return 8;
        }
    }

    private async Task<bool> AdminAlreadyExistsAsync(CancellationToken cancellationToken)
    {
        if (await _context.NhanViens.AnyAsync(n => n.ChucVu == AdminRole, cancellationToken))
        {
            return true;
        }

        return (await _userManager.GetUsersInRoleAsync(AdminRole)).Count > 0;
    }

    private static List<string> ValidateInput(
        string employeeId,
        string fullName,
        string phoneNumber,
        string email,
        string password,
        string passwordConfirmation)
    {
        var errors = new List<string>();

        if (!EmployeeIdPattern.IsMatch(employeeId))
            errors.Add("Mã nhân viên không đúng định dạng.");
        if (fullName.Length is < 2 or > 100)
            errors.Add("Họ tên phải có từ 2 đến 100 ký tự.");
        if (!PhonePattern.IsMatch(phoneNumber))
            errors.Add("Số điện thoại phải có từ 10 đến 15 chữ số.");
        if (!new EmailAddressAttribute().IsValid(email) || email.Length > 100)
            errors.Add("Email không hợp lệ hoặc dài quá 100 ký tự.");
        if (password != passwordConfirmation)
            errors.Add("Mật khẩu xác nhận không khớp.");
        if (password.Length < 12
            || !password.Any(char.IsUpper)
            || !password.Any(char.IsLower)
            || !password.Any(char.IsDigit)
            || !password.Any(character => !char.IsLetterOrDigit(character)))
        {
            errors.Add("Mật khẩu phải dài ít nhất 12 ký tự và có chữ hoa, chữ thường, số, ký tự đặc biệt.");
        }

        return errors;
    }

    private static string ReadRequired(string prompt)
    {
        Console.Write(prompt);
        return (Console.ReadLine() ?? string.Empty).Trim();
    }

    private static string ReadPassword(string prompt)
    {
        Console.Write(prompt);
        var password = new StringBuilder();

        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                return password.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0)
                {
                    password.Length--;
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
            }
        }
    }

    private static void WriteIdentityErrors(IEnumerable<IdentityError> errors)
    {
        Console.Error.WriteLine("Identity từ chối tạo tài khoản:");
        foreach (var error in errors)
        {
            Console.Error.WriteLine($"- {error.Description}");
        }
    }
}
