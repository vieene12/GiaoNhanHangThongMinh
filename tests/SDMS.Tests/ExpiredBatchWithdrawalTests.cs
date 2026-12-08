using System;
using System.Linq;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class ExpiredBatchWithdrawalTests
{
    private static HanhTrinhDonHang WaitingJourney() => new()
    {
        MaDonHang = "DH1", TrangThai = DeliveryJourneyState.WaitingForPickup,
        DotGiaoHang = new DotGiaoHang { TrangThai = DeliveryBatchState.Open },
        DonHang = new DonHang
        {
            TrangThaiDonHang = OrderStateMachine.DaPhanCong,
            TonKhos = { new TonKho { MaKhoHang = "K1", TrangThai = "Trong kho" } }
        }
    };

    [Theory]
    [InlineData(7, false)]
    [InlineData(10, false)]
    [InlineData(12, false)]
    [InlineData(13, true)]
    public void Withdrawal_waits_until_shift_has_ended(int hour, bool ended)
    {
        var date = new DateTime(2026, 12, 2);
        var assignment = new PhanCongCa { NgayLam = date,
            CaLamViec = new CaLamViec { GioBatDau = date.AddHours(8), GioKetThuc = date.AddHours(12) } };
        Assert.Equal(ended, DeliveryShiftService.HasEnded(assignment, date.AddHours(hour)));
    }

    [Fact]
    public void Overnight_shift_does_not_expire_at_midnight()
    {
        var date = new DateTime(2026, 12, 2);
        var assignment = new PhanCongCa { NgayLam = date,
            CaLamViec = new CaLamViec { GioBatDau = date.AddHours(22), GioKetThuc = date.AddHours(6) } };
        Assert.False(DeliveryShiftService.HasEnded(assignment, date.AddDays(1).AddHours(5)));
        Assert.True(DeliveryShiftService.HasEnded(assignment, date.AddDays(1).AddHours(7)));
        assignment.CaLamViec = null;
        Assert.False(DeliveryShiftService.HasEnded(assignment, date.AddDays(2)));
    }

    [Theory]
    [InlineData(DeliveryJourneyState.WaitingForPickup, true)]
    [InlineData(DeliveryJourneyState.LegacyWaitingForPickup, true)]
    [InlineData(DeliveryJourneyState.Received, false)]
    [InlineData(DeliveryJourneyState.Delivering, false)]
    [InlineData(DeliveryJourneyState.Succeeded, false)]
    [InlineData(DeliveryJourneyState.Failed, false)]
    public void Only_unpicked_journeys_can_be_withdrawn(string state, bool allowed)
    {
        var journey = WaitingJourney();
        journey.TrangThai = state;
        Assert.Equal(allowed, DeliveryBatchState.CanWithdrawUnpicked(journey, false));
        Assert.False(DeliveryBatchState.CanWithdrawUnpicked(journey, true));
    }

    [Fact]
    public void Inconsistent_order_or_inventory_prevents_withdrawal()
    {
        var journey = WaitingJourney();
        journey.DonHang!.TrangThaiDonHang = OrderStateMachine.ChoXuatPhat;
        Assert.False(DeliveryBatchState.CanWithdrawUnpicked(journey, false));
        journey.DonHang.TrangThaiDonHang = OrderStateMachine.DaPhanCong;
        journey.DonHang.TonKhos.Clear();
        Assert.False(DeliveryBatchState.CanWithdrawUnpicked(journey, false));
        journey.DonHang.TonKhos.Add(new TonKho { MaKhoHang = "K1", TrangThai = "Trong kho" });
        journey.DonHang.TonKhos.Add(new TonKho { MaKhoHang = "K2", TrangThai = "Trong kho" });
        Assert.False(DeliveryBatchState.CanWithdrawUnpicked(journey, false));
    }

    [Fact]
    public void Withdrawn_history_releases_order_without_waiting_for_other_received_goods()
    {
        var journey = WaitingJourney();
        var history = new[] { journey }.AsQueryable();
        Assert.Contains("DH1", DeliveryBatchState.OrdersInUnclosedBatches(history));
        Assert.True(OrderStateMachine.CanTransition(OrderStateMachine.DaPhanCong, OrderStateMachine.DaNhapKho));
        // Phase 3 permits this only through Admin's verified warehouse handover service.
        Assert.True(OrderStateMachine.CanTransition(OrderStateMachine.ChoXuatPhat, OrderStateMachine.DaNhapKho));
        journey.TrangThai = DeliveryJourneyState.Withdrawn;
        Assert.Empty(DeliveryBatchState.OrdersInUnclosedBatches(history));
        Assert.True(DeliveryJourneyState.IsTerminal(journey.TrangThai));
        Assert.DoesNotContain(journey.TrangThai, DeliveryJourneyState.ActiveStates);
        // A later assignment must not change the meaning of the withdrawn historical journey.
        journey.DonHang!.TrangThaiDonHang = OrderStateMachine.DangGiaoHang;
        Assert.True(DeliveryBatchState.IsJourneyReadyToClose(journey));
    }
}
