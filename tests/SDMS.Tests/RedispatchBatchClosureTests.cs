using System.Linq;
using Microsoft.EntityFrameworkCore;
using SDMS.Data;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class RedispatchBatchClosureTests
{
    private static HanhTrinhDonHang ReturnedJourney(string batchState) => new()
    {
        MaDonHang = "DH1", MaNhanVien = "SHIPPER-CU",
        TrangThai = DeliveryJourneyState.Failed,
        TrangThaiXuLyThatBai = FailedDeliveryResolutionState.Returned,
        MaKhoHoan = "K1",
        DonHang = new DonHang { MaDonHang = "DH1", TrangThaiDonHang = OrderStateMachine.DaNhapKho },
        DotGiaoHang = new DotGiaoHang { TrangThai = batchState }
    };

    [Theory]
    [InlineData(DeliveryBatchState.Open, true)]
    [InlineData(DeliveryBatchState.Delivering, true)]
    [InlineData(DeliveryBatchState.Completed, false)]
    public void Returned_order_waits_for_its_own_batch_to_close(string phase, bool blocked)
    {
        var journey = ReturnedJourney(phase);
        Assert.Equal(blocked, DeliveryBatchState.OrdersInUnclosedBatches(new[] { journey }.AsQueryable()).Contains("DH1"));
    }

    [Fact]
    public void Closing_old_batch_releases_order_for_delivery_or_transfer()
    {
        var journey = ReturnedJourney(DeliveryBatchState.Delivering);
        journey.DonHang!.TonKhos.Add(new TonKho { MaKhoHang = "K1", TrangThai = "Trong kho" });
        var history = new[] { journey }.AsQueryable();
        Assert.True(DeliveryBatchState.IsJourneyReadyToClose(journey));
        Assert.Contains("DH1", DeliveryBatchState.OrdersInUnclosedBatches(history));
        journey.DotGiaoHang!.TrangThai = DeliveryBatchState.Completed;
        Assert.DoesNotContain("DH1", DeliveryBatchState.OrdersInUnclosedBatches(history));
    }

    [Fact]
    public void One_completed_batch_does_not_hide_another_unclosed_batch_for_same_order()
    {
        var history = new[] { ReturnedJourney(DeliveryBatchState.Completed), ReturnedJourney(DeliveryBatchState.Delivering) }.AsQueryable();
        Assert.Contains("DH1", DeliveryBatchState.OrdersInUnclosedBatches(history));
        Assert.DoesNotContain("DH2", DeliveryBatchState.OrdersInUnclosedBatches(history));
    }

    [Fact]
    public void Legacy_journey_without_batch_is_not_mistaken_for_unclosed_batch()
    {
        var journey = ReturnedJourney(DeliveryBatchState.Completed);
        journey.DotGiaoHang = null;
        Assert.Empty(DeliveryBatchState.OrdersInUnclosedBatches(new[] { journey }.AsQueryable()));
    }

    [Fact]
    public void SqlServer_translates_redispatch_guard_and_candidate_filter_without_database_access()
    {
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=ModelOnly;Integrated Security=true;TrustServerCertificate=true").Options);
        var blockedOrders = DeliveryBatchState.OrdersInUnclosedBatches(context.HanhTrinhDonHangs);
        var candidates = context.DonHangs.Where(d => d.TrangThaiDonHang == OrderStateMachine.DaNhapKho
            && !blockedOrders.Contains(d.MaDonHang));
        var guard = blockedOrders.Where(id => id == "DH1");
        Assert.Contains("DotGiaoHang", candidates.ToQueryString());
        Assert.Contains("Đã hoàn thành", guard.ToQueryString());
    }
}
