namespace SDMS.Models;

public sealed record AdminDashboardViewModel
{
    public decimal TotalRevenue { get; init; }
    public int ActiveShippers { get; init; }
    public double SuccessRate { get; init; }
    public int PendingBacklog { get; init; }
    public IReadOnlyList<NhatKyHeThong> RecentLogs { get; init; } = [];
}
