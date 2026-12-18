// ============================================================================
// OperationsAnalyticsController.cs — Trang Phân tích hiệu suất vận hành (SLA, kho, Shipper, cảnh báo).
// ============================================================================

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SDMS.Services;

namespace SDMS.Controllers;

[Authorize(Roles = RoleNames.Admin)]
[ActiveOperationalEmployee]
public sealed class OperationsAnalyticsController(OperationsAnalyticsService service) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(
        DateOnly? fromDate,
        DateOnly? toDate,
        int? rangeDays,
        string? warehouseId,
        string? compareWarehouseId,
        CancellationToken cancellationToken)
    {
        var result = await service.AnalyzeAsync(fromDate, toDate, rangeDays, warehouseId, compareWarehouseId, cancellationToken);
        return result is null ? BadRequest("Bộ lọc kho hoặc khoảng thời gian không hợp lệ.") : View(result);
    }
}
