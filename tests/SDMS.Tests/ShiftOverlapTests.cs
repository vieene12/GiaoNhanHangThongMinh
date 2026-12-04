using System;
using SDMS.Models;
using SDMS.Services;
using Xunit;

namespace SDMS.Tests;

public class ShiftOverlapTests
{
    [Theory]
    [InlineData(8, 12, 0, 8, 12, true)]
    [InlineData(8, 12, 0, 10, 14, true)]
    [InlineData(8, 12, 0, 9, 11, true)]
    [InlineData(8, 12, 0, 12, 16, false)]
    [InlineData(8, 12, 0, 6, 8, false)]
    [InlineData(22, 6, 1, 5, 9, true)]
    [InlineData(22, 6, 1, 6, 10, false)]
    [InlineData(1, 5, -1, 22, 6, true)]
    [InlineData(8, 12, 1, 8, 12, false)]
    public void Conflict_check_handles_duplicate_contained_adjacent_and_overnight_shifts(
        int firstStart, int firstEnd, int secondDayOffset, int secondStart, int secondEnd, bool overlaps)
    {
        var date = new DateTime(2026, 12, 2);
        var first = new CaLamViec { GioBatDau = date.AddHours(firstStart), GioKetThuc = date.AddHours(firstEnd) };
        var second = new CaLamViec { GioBatDau = date.AddHours(secondStart), GioKetThuc = date.AddHours(secondEnd) };
        var secondDate = date.AddDays(secondDayOffset);
        Assert.Equal(overlaps, DeliveryShiftService.Overlaps(first, date, second, secondDate));
        Assert.Equal(overlaps, DeliveryShiftService.Overlaps(second, secondDate, first, date));
    }
}
