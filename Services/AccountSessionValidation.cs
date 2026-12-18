// ============================================================================
// AccountSessionValidation.cs — Kiểm tra hiệu lực phiên đăng nhập cookie (tự động đăng xuất
// nếu tài khoản bị khóa, đổi vai trò hoặc nhân viên đã nghỉ việc).
// ============================================================================

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using SDMS.Models;

namespace SDMS.Services;

public static class AccountSessionValidation
{
    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var signIn = context.HttpContext.RequestServices.GetRequiredService<SignInManager<ApplicationUser>>();
        var user = await signIn.ValidateSecurityStampAsync(context.Principal);
        if (user == null || await signIn.UserManager.IsLockedOutAsync(user))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        await SecurityStampValidator.ValidatePrincipalAsync(context);
    }
}
