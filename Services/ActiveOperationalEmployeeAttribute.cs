// ============================================================================
// ActiveOperationalEmployeeAttribute.cs — Filter bảo vệ các action vận hành: chỉ cho phép
// nhân viên đang ở trạng thái 'Đang làm việc' thao tác nghiệp vụ.
// ============================================================================

using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;

namespace SDMS.Services;

[AttributeUsage(AttributeTargets.Class)]
public sealed class ActiveOperationalEmployeeAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var employee = await db.NhanViens.AsNoTracking().FirstOrDefaultAsync(n => n.UserId == userId);
        if (employee == null || employee.TrangThaiLamViec != "Đang làm việc"
            || !user.IsInRole(employee.ChucVu))
        {
            context.Result = new ForbidResult();
            return;
        }
        await next();
    }
}
