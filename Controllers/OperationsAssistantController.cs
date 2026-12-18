// ============================================================================
// OperationsAssistantController.cs — Giao diện & API AJAX cho Trợ lý AI Vận hành (Admin).
// ============================================================================

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Admin)]
[ActiveOperationalEmployee]
[AutoValidateAntiforgeryToken]
public sealed class OperationsAssistantController(
    OperationsAssistantService assistant,
    ApplicationDbContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? rangeDays, CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(cancellationToken)) return Forbid();
        var days = rangeDays is 7 or 30 or 90 or 365 ? rangeDays.Value : OperationsAnalyticsService.DefaultRangeDays;
        var vm = new OperationsAssistantViewModel(null, days, null, OperationsAssistantService.DefaultSuggestedQuestions);
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Ask(string? question, int? rangeDays, CancellationToken cancellationToken)
    {
        if (!await IsActiveAdminAsync(cancellationToken)) return Forbid();
        var days = rangeDays is 7 or 30 or 90 or 365 ? rangeDays.Value : OperationsAnalyticsService.DefaultRangeDays;
        var answer = await assistant.AskAsync(question, days, cancellationToken);
        if (string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
        {
            return Json(new
            {
                question = question?.Trim(),
                rangeDays = answer.RangeDays,
                intentLabel = answer.IntentLabel,
                summary = answer.Summary,
                highlights = answer.Highlights,
                isClarification = answer.IsClarification,
                isMutationRefused = answer.IsMutationRefused,
                fromDate = answer.FromDate.ToString("dd/MM/yyyy"),
                toDate = answer.ToDate.ToString("dd/MM/yyyy"),
                generatedAt = answer.GeneratedAt.ToString("HH:mm:ss dd/MM/yyyy"),
                actionLinks = answer.ActionLinks.Select(l => new
                {
                    label = l.Label,
                    url = string.IsNullOrEmpty(l.WarehouseId)
                        ? Url.Action(l.Action, l.Controller)
                        : Url.Action(l.Action, l.Controller, new { warehouseId = l.WarehouseId })
                }),
                evidence = answer.Evidence.Select(e => new
                {
                    source = e.Source,
                    metric = e.Metric,
                    value = e.Value,
                    timeWindow = e.TimeWindow
                }),
                followUpQuestions = answer.FollowUpQuestions
            });
        }
        var vm = new OperationsAssistantViewModel(question?.Trim(), answer.RangeDays, answer, OperationsAssistantService.DefaultSuggestedQuestions);
        return View(nameof(Index), vm);
    }

    private async Task<bool> IsActiveAdminAsync(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return false;
        return await db.NhanViens.AsNoTracking()
            .AnyAsync(n => n.UserId == userId && n.ChucVu == RoleNames.Admin && n.TrangThaiLamViec == "Đang làm việc", cancellationToken);
    }
}
