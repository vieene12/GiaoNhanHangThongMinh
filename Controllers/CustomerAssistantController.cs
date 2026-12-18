// ============================================================================
// CustomerAssistantController.cs — Giao diện & API AJAX cho Trợ lý AI Khách hàng (Customer).
// ============================================================================

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Customer)]
[AutoValidateAntiforgeryToken]
public sealed class CustomerAssistantController(
    CustomerAssistantService assistant,
    ApplicationDbContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var customer = await GetCurrentCustomerAsync(cancellationToken);
        if (customer is null) return Forbid();
        var vm = new CustomerAssistantViewModel(customer.HoTen, null, null, CustomerAssistantService.DefaultSuggestedQuestions);
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Ask(string? question, CancellationToken cancellationToken)
    {
        var customer = await GetCurrentCustomerAsync(cancellationToken);
        if (customer is null) return Forbid();
        var answer = await assistant.AskAsync(customer.MaKhachHang, question, cancellationToken);
        if (string.Equals(Request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
        {
            return Json(new
            {
                question = question?.Trim(),
                intentLabel = answer.IntentLabel,
                summary = answer.Summary,
                highlights = answer.Highlights,
                isClarification = answer.IsClarification,
                isMutationRefused = answer.IsMutationRefused,
                generatedAt = answer.GeneratedAt.ToString("HH:mm:ss dd/MM/yyyy"),
                actionLinks = answer.ActionLinks.Select(l => new
                {
                    label = l.Label,
                    url = Url.Action(l.Action, l.Controller)
                }),
                evidence = answer.Evidence.Select(e => new
                {
                    source = e.Source,
                    metric = e.Item,
                    value = e.Value,
                    timeWindow = e.Timestamp
                }),
                followUpQuestions = answer.FollowUpQuestions
            });
        }
        var vm = new CustomerAssistantViewModel(customer.HoTen, question?.Trim(), answer, CustomerAssistantService.DefaultSuggestedQuestions);
        return View(nameof(Index), vm);
    }

    private async Task<KhachHang?> GetCurrentCustomerAsync(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await db.KhachHangs.AsNoTracking()
            .FirstOrDefaultAsync(k => k.UserId == userId, cancellationToken);
    }
}
