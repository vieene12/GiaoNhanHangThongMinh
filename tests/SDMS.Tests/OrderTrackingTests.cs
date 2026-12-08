using System;
using System.Text.Json;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class OrderTrackingTests
{
    [Theory]
    [InlineData(DeliveryTaskKind.Returned)]
    [InlineData(DeliveryTaskKind.ReturnFailed)]
    public void Sender_return_result_is_not_reported_as_customer_delivery(string status)
    {
        var order = new DonHang { TrangThaiDonHang = status };
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang { TrangThai = status, LoaiNhiemVu = DeliveryTaskKind.SenderReturn, ThoiGianNhanHang = new DateTime(2026,12,1,8,0,0), ThoiGianHoanThanh = new DateTime(2026,12,1,9,0,0) });
        var steps = Steps(order);
        Assert.Equal(status, steps[3].GetProperty("title").GetString());
        Assert.True(steps[3].GetProperty("completed").GetBoolean());
        Assert.Equal("01/12/2026 09:00", steps[3].GetProperty("time").GetString());
    }

    private static JsonElement Steps(DonHang order) => JsonSerializer.SerializeToElement(OrderTracking.CreateSteps(order));

    [Fact]
    public void Refusal_without_physical_receipt_does_not_invent_warehouse_or_shipping_history()
    {
        var steps = Steps(new DonHang { TrangThaiDonHang = WarehouseRules.Refused, NgayHoanThanh = DateTime.Today });
        Assert.False(steps[1].GetProperty("completed").GetBoolean());
        Assert.False(steps[2].GetProperty("completed").GetBoolean());
        Assert.Equal(WarehouseRules.Refused, steps[3].GetProperty("title").GetString());
    }

    [Fact]
    public void Pickup_uses_separate_receipt_time_instead_of_assignment_time()
    {
        var assigned = new DateTime(2026, 12, 1, 8, 0, 0);
        var order = new DonHang { TrangThaiDonHang = OrderStateMachine.ChoXuatPhat };
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Received, ThoiGianTiepNhan = assigned,
            ThoiGianNhanHang = assigned.AddHours(2)
        });
        Assert.Equal("01/12/2026 10:00", Steps(order)[2].GetProperty("time").GetString());
    }

    [Fact]
    public void Tracking_uses_actual_receipt_and_pickup_times()
    {
        var created = new DateTime(2026, 12, 1, 8, 0, 0);
        var order = new DonHang { ThoiGianTao = created, TrangThaiDonHang = OrderStateMachine.DangGiaoHang };
        order.NhapKhos.Add(new NhapKho { ThoiGianNhap = created.AddDays(2) });
        order.NhapKhos.Add(new NhapKho { ThoiGianNhap = created.AddDays(1) });
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Delivering, ThoiGianTiepNhan = created.AddDays(2).AddHours(3)
        });

        var steps = Steps(order);
        Assert.Equal("02/12/2026 08:00", steps[1].GetProperty("time").GetString());
        Assert.Equal("03/12/2026 11:00", steps[2].GetProperty("time").GetString());
        Assert.False(steps[3].GetProperty("completed").GetBoolean());
    }

    [Theory]
    [InlineData(OrderStateMachine.MoiTao, false)]
    [InlineData(OrderStateMachine.GiaoThanhCong, true)]
    public void Missing_history_never_invents_timestamps(string status, bool completed)
    {
        var steps = Steps(new DonHang { TrangThaiDonHang = status });
        Assert.Equal(completed ? "Chưa xác định" : "Đang chờ...", steps[1].GetProperty("time").GetString());
        Assert.Equal(completed ? "Chưa xác định" : "Đang chờ...", steps[2].GetProperty("time").GetString());
        Assert.Equal(completed ? "Chưa xác định" : "Đang đợi...", steps[3].GetProperty("time").GetString());
    }

    [Fact]
    public void Latest_failure_is_selected_by_completion_time_not_collection_order()
    {
        var order = new DonHang { TrangThaiDonHang = OrderStateMachine.GiaoThatBai };
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Failed, ThoiGianTiepNhan = new DateTime(2026, 12, 3, 9, 0, 0),
            ThoiGianHoanThanh = new DateTime(2026, 12, 3, 11, 0, 0), LyDoThatBai = "Lý do mới"
        });
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            TrangThai = DeliveryJourneyState.Failed, ThoiGianTiepNhan = new DateTime(2026, 12, 2, 9, 0, 0),
            ThoiGianHoanThanh = new DateTime(2026, 12, 2, 11, 0, 0), LyDoThatBai = "Lý do cũ"
        });
        var final = Steps(order)[3];
        Assert.Contains("Lý do mới", final.GetProperty("desc").GetString());
        Assert.Equal("03/12/2026 11:00", final.GetProperty("time").GetString());
    }

    [Fact]
    public void A_new_waiting_assignment_does_not_report_its_assignment_time_as_pickup()
    {
        var day = new DateTime(2026, 12, 1);
        var order = new DonHang { TrangThaiDonHang = OrderStateMachine.DaPhanCong };
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
            { TrangThai = DeliveryJourneyState.Failed, ThoiGianTiepNhan = day });
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
            { TrangThai = DeliveryJourneyState.WaitingForPickup, ThoiGianTiepNhan = day.AddDays(1) });
        order.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
            { TrangThai = DeliveryJourneyState.Withdrawn, ThoiGianTiepNhan = day.AddDays(2) });
        var shipping = Steps(order)[2];
        Assert.False(shipping.GetProperty("completed").GetBoolean());
        Assert.Equal("Đang chờ...", shipping.GetProperty("time").GetString());
    }
}
