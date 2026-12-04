using System;
using System.Linq;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SDMS.Data.Migrations;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class LegacyCodTests
{
    [Theory]
    [InlineData(CodPaymentState.Collected, true)]
    [InlineData(CodPaymentState.Submitted, true)]
    [InlineData(CodPaymentState.Reconciled, true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Chưa thanh toán", false)]
    [InlineData("Đã thanh toán", false)]
    [InlineData("Hủy", false)]
    [InlineData("Trạng thái lạ", false)]
    public void Unverified_states_do_not_count_as_collected_or_allow_settlement(string state, bool confirmed)
    {
        Assert.Equal(confirmed, CodPaymentState.HasConfirmedCollection(state));
        if (!confirmed)
        {
            Assert.False(CodPaymentState.CanTransition(state, CodPaymentState.Submitted));
            Assert.False(CodPaymentState.CanTransition(state, CodPaymentState.Reconciled));
        }
    }

    [Fact]
    public void Settlement_migration_never_rewrites_legacy_payment_states()
    {
        var migration = new AddFailedDeliveryAndCodSettlement();
        var statements = migration.UpOperations.OfType<SqlOperation>().ToList();
        Assert.NotEmpty(statements);
        Assert.All(statements, operation => Assert.False(operation.Sql.Contains("ThanhToan", StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(statements, operation => operation.Sql.Contains("TrangThaiXuLyThatBai"));
    }
}
