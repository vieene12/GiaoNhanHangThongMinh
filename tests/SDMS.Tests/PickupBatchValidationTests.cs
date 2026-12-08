using System;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class PickupBatchValidationTests
{
    private static readonly DateTime Now = new(2026, 12, 2, 10, 0, 0);

    private static (HanhTrinhDonHang Journey, DotGiaoHang Batch) CreateAssignment(int count = 1)
    {
        var batch = new DotGiaoHang
        {
            MaDotGiaoHang = "DGH1", TrangThai = DeliveryBatchState.Open,
            PhanCongCa = new PhanCongCa
            {
                MaNhanVien = "SHIPPER1", TrangThai = ShiftAssignmentState.Scheduled,
                NgayLam = Now.Date,
                GioVaoThucTe = Now.Date.AddHours(8),
                CaLamViec = new CaLamViec { GioBatDau = Now.Date.AddHours(8), GioKetThuc = Now.Date.AddHours(12) }
            }
        };
        var journey = new HanhTrinhDonHang
        {
            MaHanhTrinh = "HT1", MaDonHang = "DH1", MaNhanVien = "SHIPPER1", MaDotGiaoHang = "DGH1"
        };
        batch.HanhTrinhDonHangs.Add(journey);
        for (var i = 1; i < count; i++) batch.HanhTrinhDonHangs.Add(new HanhTrinhDonHang
        {
            MaHanhTrinh = "HT" + (i + 1), MaDonHang = "DH" + (i + 1), MaNhanVien = "SHIPPER1", MaDotGiaoHang = "DGH1"
        });
        return (journey, batch);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    public void Pickup_checks_assigned_batch_capacity(int count, bool accepted)
    {
        var (journey, batch) = CreateAssignment(count);
        Assert.Equal(accepted, DeliveryShiftService.ValidatePickupBatch(journey, batch, Now) == null);
    }

    [Theory]
    [InlineData(DeliveryBatchState.Delivering)]
    [InlineData(DeliveryBatchState.Completed)]
    public void Pickup_cannot_bypass_dispatch_lock(string phase)
    {
        var (journey, batch) = CreateAssignment();
        batch.TrangThai = phase;
        Assert.NotNull(DeliveryShiftService.ValidatePickupBatch(journey, batch, Now));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(13)]
    public void Pickup_requires_assignees_shift_to_be_current(int hour)
    {
        var (journey, batch) = CreateAssignment();
        Assert.NotNull(DeliveryShiftService.ValidatePickupBatch(journey, batch, Now.Date.AddHours(hour)));
    }

    [Fact]
    public void Another_employees_shift_cannot_authorize_the_assigned_journey()
    {
        var (journey, batch) = CreateAssignment();
        batch.PhanCongCa!.MaNhanVien = "ADMIN1";
        Assert.NotNull(DeliveryShiftService.ValidatePickupBatch(journey, batch, Now));
    }

    [Fact]
    public void Missing_batch_or_wrong_batch_membership_is_rejected()
    {
        var (journey, batch) = CreateAssignment();
        Assert.NotNull(DeliveryShiftService.ValidatePickupBatch(journey, null, Now));
        batch.HanhTrinhDonHangs.Clear();
        Assert.NotNull(DeliveryShiftService.ValidatePickupBatch(journey, batch, Now));
    }

    [Fact]
    public void Inactive_shift_assignment_is_rejected()
    {
        var (journey, batch) = CreateAssignment();
        batch.PhanCongCa!.TrangThai = "Đã hủy";
        Assert.NotNull(DeliveryShiftService.ValidatePickupBatch(journey, batch, Now));
    }
}
