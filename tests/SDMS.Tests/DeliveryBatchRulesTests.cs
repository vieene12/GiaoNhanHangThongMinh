using System;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class DeliveryBatchRulesTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(19, true)]
    [InlineData(20, false)]
    [InlineData(21, false)]
    [InlineData(-1, false)]
    public void Batch_accepts_at_most_twenty_orders(int count, bool expected)
    {
        Assert.Equal(expected, DeliveryBatchState.CanAcceptOrder(count));
    }

    [Theory]
    [InlineData(DeliveryBatchState.Open, true)]
    [InlineData(DeliveryBatchState.Delivering, false)]
    [InlineData(DeliveryBatchState.Completed, false)]
    public void Dispatch_locks_further_assignments_even_below_twenty(string phase, bool expected)
    {
        Assert.Equal(expected, DeliveryBatchState.CanAcceptOrder(1, phase));
    }

    [Fact]
    public void Received_journey_still_blocks_duplicate_active_assignment()
    {
        Assert.Contains(DeliveryJourneyState.Received, DeliveryJourneyState.ActiveStates);
    }

    [Theory]
    [InlineData(0, DeliveryBatchState.Open, DeliveryJourneyState.Received, false)]
    [InlineData(1, DeliveryBatchState.Open, DeliveryJourneyState.Received, true)]
    [InlineData(20, DeliveryBatchState.Open, DeliveryJourneyState.Received, true)]
    [InlineData(21, DeliveryBatchState.Open, DeliveryJourneyState.Received, false)]
    [InlineData(1, DeliveryBatchState.Delivering, DeliveryJourneyState.Received, false)]
    [InlineData(1, DeliveryBatchState.Completed, DeliveryJourneyState.Received, false)]
    [InlineData(1, DeliveryBatchState.Open, DeliveryJourneyState.WaitingForPickup, false)]
    public void Starting_requires_receiving_batch_with_one_to_twenty_received_orders(int count, string phase, string journeyState, bool expected)
    {
        var batch = new DotGiaoHang { TrangThai = phase };
        for (var i = 0; i < count; i++) batch.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = journeyState, DonHang = new DonHang { TrangThaiDonHang = OrderStateMachine.ChoXuatPhat }
        });
        Assert.Equal(expected, DeliveryBatchState.CanStart(batch));
    }

    [Fact]
    public void Scanned_order_must_wait_for_dispatch_before_delivery_result()
    {
        Assert.True(OrderStateMachine.CanTransition(OrderStateMachine.DaPhanCong, OrderStateMachine.ChoShipperNhan));
        Assert.True(OrderStateMachine.CanTransition(OrderStateMachine.ChoShipperNhan, OrderStateMachine.ChoXuatPhat));
        Assert.False(OrderStateMachine.CanTransition(OrderStateMachine.DaPhanCong, OrderStateMachine.ChoXuatPhat));
        Assert.False(OrderStateMachine.CanTransition(OrderStateMachine.DaPhanCong, OrderStateMachine.DangGiaoHang));
        Assert.False(OrderStateMachine.CanTransition(OrderStateMachine.ChoXuatPhat, OrderStateMachine.GiaoThanhCong));
        Assert.False(OrderStateMachine.CanTransition(OrderStateMachine.ChoXuatPhat, OrderStateMachine.GiaoThatBai));
        Assert.True(OrderStateMachine.CanTransition(OrderStateMachine.ChoXuatPhat, OrderStateMachine.DangGiaoHang));
    }

    [Fact]
    public void Batch_cannot_start_if_one_assigned_order_is_not_picked_up()
    {
        var batch = new DotGiaoHang();
        batch.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Received,
            DonHang = new DonHang { TrangThaiDonHang = OrderStateMachine.ChoXuatPhat }
        });
        batch.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.WaitingForPickup,
            DonHang = new DonHang { TrangThaiDonHang = OrderStateMachine.DaPhanCong }
        });
        Assert.False(DeliveryBatchState.CanStart(batch));
    }

    [Fact]
    public void Batch_cannot_start_when_order_and_journey_states_disagree()
    {
        var batch = new DotGiaoHang();
        batch.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Received,
            DonHang = new DonHang { TrangThaiDonHang = OrderStateMachine.DaNhapKho }
        });
        Assert.False(DeliveryBatchState.CanStart(batch));
    }

    [Fact]
    public void Overnight_shift_is_active_after_midnight()
    {
        var assignment = new PhanCongCa
        {
            NgayLam = new DateTime(2026, 11, 30),
            CaLamViec = new CaLamViec
            {
                GioBatDau = new DateTime(1900, 1, 1, 22, 0, 0),
                GioKetThuc = new DateTime(1900, 1, 1, 6, 0, 0)
            }
        };

        Assert.True(DeliveryShiftService.IsActive(assignment, new DateTime(2026, 12, 1, 2, 0, 0)));
        Assert.False(DeliveryShiftService.IsActive(assignment, new DateTime(2026, 12, 1, 7, 0, 0)));
    }

    [Fact]
    public void Failed_delivery_can_return_to_inventory_for_retry()
    {
        Assert.True(OrderStateMachine.CanTransition(
            OrderStateMachine.GiaoThatBai,
            OrderStateMachine.DaNhapKho));
    }

    [Theory]
    [InlineData(CodPaymentState.Collected, CodPaymentState.Submitted, true)]
    [InlineData(CodPaymentState.Submitted, CodPaymentState.Reconciled, true)]
    [InlineData(CodPaymentState.Collected, CodPaymentState.Reconciled, false)]
    [InlineData(CodPaymentState.Reconciled, CodPaymentState.Submitted, false)]
    public void Cod_must_follow_collection_remittance_reconciliation(
        string currentState,
        string nextState,
        bool expected)
    {
        Assert.Equal(expected, CodPaymentState.CanTransition(currentState, nextState));
    }
}
