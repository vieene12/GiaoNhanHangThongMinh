using System;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class DeliveryConsistencyTests
{
    [Theory]
    [InlineData(FailedDeliveryResolutionState.PendingReturn, "K1", false)]
    [InlineData(FailedDeliveryResolutionState.Returned, "K2", false)]
    [InlineData(FailedDeliveryResolutionState.Returned, "K1", true)]
    public void Failed_journey_requires_completed_return_to_the_recorded_warehouse(string resolution, string warehouse, bool expected)
    {
        var journey = new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Failed,
            TrangThaiXuLyThatBai = resolution, MaKhoHoan = "K1",
            DonHang = new DonHang { TrangThaiDonHang = OrderStateMachine.DaNhapKho }
        };
        journey.DonHang.TonKhos.Add(new TonKho { MaKhoHang = warehouse, TrangThai = "Trong kho" });
        Assert.Equal(expected, DeliveryBatchState.IsJourneyReadyToClose(journey));
    }

    [Fact]
    public void Successful_delivery_cannot_close_while_stock_is_in_warehouse()
    {
        var journey = new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Succeeded,
            DonHang = new DonHang { TrangThaiDonHang = OrderStateMachine.GiaoThanhCong }
        };
        Assert.True(DeliveryBatchState.IsJourneyReadyToClose(journey));
        journey.DonHang.TonKhos.Add(new TonKho { TrangThai = "Trong kho" });
        Assert.False(DeliveryBatchState.IsJourneyReadyToClose(journey));
    }

    [Fact]
    public void Shift_boundaries_and_overlap_are_enforced()
    {
        var shift = new CaLamViec { GioBatDau = DateTime.Today.AddHours(8), GioKetThuc = DateTime.Today.AddHours(12) };
        var assignment = new PhanCongCa { NgayLam = DateTime.Today, CaLamViec = shift };
        Assert.False(DeliveryShiftService.IsActive(assignment, DateTime.Today.AddHours(7)));
        Assert.True(DeliveryShiftService.IsActive(assignment, DateTime.Today.AddHours(10)));
        Assert.False(DeliveryShiftService.IsActive(assignment, DateTime.Today.AddHours(13)));
        Assert.True(DeliveryShiftService.Overlaps(shift, DateTime.Today, shift, DateTime.Today));
        Assert.False(DeliveryShiftService.Overlaps(shift, DateTime.Today, shift, DateTime.Today.AddDays(1)));
    }

    [Fact]
    public void SqlServer_model_protects_active_orders_batches_and_route_fk()
    {
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;Integrated Security=true;TrustServerCertificate=true").Options);
        var journey = context.Model.FindEntityType(typeof(HanhTrinhDonHang))!;
        Assert.Contains(journey.GetIndexes(), i => i.IsUnique && i.GetFilter()!.Contains("Đang giao"));
        Assert.Contains(journey.GetForeignKeys(), fk => fk.PrincipalEntityType.ClrType == typeof(TuyenGiao));
        var batch = context.Model.FindEntityType(typeof(DotGiaoHang))!;
        Assert.Contains(batch.GetIndexes(), i => i.IsUnique && i.GetFilter() == "[TrangThai] IN (N'Đang nhận đơn', N'Đang giao')");
        Assert.Contains(journey.GetIndexes(), i => i.IsUnique && i.GetFilter() != null && i.GetFilter()!.Contains("Đã nhận hàng"));
    }
}
