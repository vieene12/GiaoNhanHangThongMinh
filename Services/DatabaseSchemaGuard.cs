// ============================================================================
// DatabaseSchemaGuard.cs — Kiểm tra schema CSDL khi khởi động; chặn khởi chạy nếu thiếu migration.
// ============================================================================

using Microsoft.EntityFrameworkCore;
using SDMS.Data;

namespace SDMS.Services;

public static class DatabaseSchemaGuard
{
    public static async Task EnsureCurrentAsync(ApplicationDbContext db)
    {
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
        if (pending.Length == 0) return;
        var connection = db.Database.GetDbConnection();
        throw new InvalidOperationException(
            $"Database schema is not ready for '{connection.Database}' on '{connection.DataSource}': {pending.Length} migration(s) pending, latest {pending[^1]}. " +
            "Back up and verify the configured database, then apply its pending EF Core migrations before starting SDMS. " +
            "No migrations were applied automatically. See docs/verification/fix-schema-2026-12-11.md.");
    }
}
