// ============================================================================
// ShipperAssistantController.cs — Giao diện & API AJAX cho Trợ lý AI Shipper (Feature 4, chỉ đọc).
// ============================================================================

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Shipper)]
[ActiveOperationalEmployee]
[AutoValidateAntiforgeryToken]
public sealed class ShipperAssistantController(
    ShipperAssistantService assistant,
    ApplicationDbContext db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var shipper = await GetCurrentShipperAsync(cancellationToken);
        if (shipper is null) return Forbid();
        var vm = new ShipperAssistantViewModel(shipper.HoTen, null, null, ShipperAssistantService.DefaultSuggestedQuestions);
        return View(vm);
    }

    [HttpPost]
    public async Task<IActionResult> Ask(string? question, CancellationToken cancellationToken)
    {
        var shipper = await GetCurrentShipperAsync(cancellationToken);
        if (shipper is null) return Forbid();

        var answer = await assistant.AskAsync(shipper.MaNhanVien, shipper.HoTen, question, cancellationToken);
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

        var vm = new ShipperAssistantViewModel(shipper.HoTen, question?.Trim(), answer, ShipperAssistantService.DefaultSuggestedQuestions);
        return View(nameof(Index), vm);
    }

    private async Task<NhanVien?> GetCurrentShipperAsync(CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await db.NhanViens.AsNoTracking()
            .FirstOrDefaultAsync(n => n.UserId == userId
                && n.ChucVu == RoleNames.Shipper
                && n.TrangThaiLamViec == "Đang làm việc", cancellationToken);
    }
}
