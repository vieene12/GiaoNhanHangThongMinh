// ============================================================================
// AdminDashboardViewModel.cs — ViewModel tổng hợp KPI, hàng đợi việc cần xử lý,
// biểu đồ 14 ngày và nhật ký gần nhất cho trang Tổng quan Admin (Views/Admin/Index).
// ============================================================================

namespace SDMS.Models;

public sealed record DashboardDailyPoint(string Label, int Count);
public sealed record DashboardStatusGroup(string Label, int Count, string Color);

public sealed record AdminDashboardViewModel
{
    public decimal TotalRevenue { get; init; }
    public int ActiveShippers { get; init; }
    public double SuccessRate { get; init; }
    public int PendingBacklog { get; init; }
    public int TotalOrders { get; init; }
    public int PendingInspectionCount { get; init; }
    public int PendingDispatchCount { get; init; }
    public int PendingCodConfirmCount { get; init; }
    public int PendingTransferIssueCount { get; init; }
    public string TrendRangeLabel { get; init; } = "14 ngày gần nhất";
    public IReadOnlyList<DashboardDailyPoint> DailyTrend { get; init; } = [];
    public IReadOnlyList<DashboardStatusGroup> StatusGroups { get; init; } = [];
    public IReadOnlyList<NhatKyHeThong> RecentLogs { get; init; } = [];
}
