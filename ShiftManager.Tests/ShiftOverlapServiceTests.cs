using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Data;
using ShiftManager.Api.Models;
using ShiftManager.Api.Services;

namespace ShiftManager.Tests;

public class ShiftOverlapServiceTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    [Theory]
    [InlineData("08:00", "16:00", true)]
    [InlineData("22:00", "06:00", true)]
    [InlineData("08:00", "08:00", false)]
    public void HasValidDuration_ReturnsExpectedResult(string start, string end, bool expected)
    {
        var result = ShiftOverlapService.HasValidDuration(TimeOnly.Parse(start), TimeOnly.Parse(end));
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("08:00", "16:00", false)]
    [InlineData("22:00", "06:00", true)]
    [InlineData("23:59", "00:01", true)]
    public void CrossesMidnight_ReturnsExpectedResult(string start, string end, bool expected)
    {
        var result = ShiftOverlapService.CrossesMidnight(TimeOnly.Parse(start), TimeOnly.Parse(end));
        Assert.Equal(expected, result);
    }

    [Fact]
    public void BuildRange_OvernightShift_EndsOnNextDay()
    {
        var date = new DateOnly(2027, 1, 10);
        var range = ShiftOverlapService.BuildRange(date, new TimeOnly(22, 0), new TimeOnly(6, 0));

        Assert.Equal(new DateTime(2027, 1, 10, 22, 0, 0), range.Start);
        Assert.Equal(new DateTime(2027, 1, 11, 6, 0, 0), range.End);
    }

    [Theory]
    [InlineData("08:00", "12:00", "12:00", "16:00", false)] // Adjacent shifts
    [InlineData("08:00", "12:00", "11:00", "15:00", true)]  // Partial overlap
    [InlineData("08:00", "16:00", "10:00", "12:00", true)]  // Contained shift
    [InlineData("08:00", "12:00", "08:00", "12:00", true)]  // Exact duplicate
    [InlineData("08:00", "12:00", "13:00", "17:00", false)] // Separated shifts
    public void RangesOverlap_SameDayCases_ReturnExpectedResult(
        string startA, string endA, string startB, string endB, bool expected)
    {
        var date = new DateOnly(2027, 1, 10);
        var rangeA = ShiftOverlapService.BuildRange(date, TimeOnly.Parse(startA), TimeOnly.Parse(endA));
        var rangeB = ShiftOverlapService.BuildRange(date, TimeOnly.Parse(startB), TimeOnly.Parse(endB));

        Assert.Equal(expected, ShiftOverlapService.RangesOverlap(rangeA, rangeB));
    }

    [Fact]
    public async Task HasOverlapAsync_PreviousDayOvernightShiftInvadesMorning_ReturnsTrue()
    {
        await using var context = CreateInMemoryContext();
        context.Shifts.Add(new Shift
        {
            EmployeeId = 1,
            Date = new DateOnly(2027, 1, 10),
            StartTime = new TimeOnly(22, 0),
            EndTime = new TimeOnly(6, 0)
        });
        await context.SaveChangesAsync();

        var service = new ShiftOverlapService(context);

        var hasOverlap = await service.HasOverlapAsync(
            employeeId: 1,
            date: new DateOnly(2027, 1, 11),
            startTime: new TimeOnly(5, 0),
            endTime: new TimeOnly(10, 0));

        Assert.True(hasOverlap);
    }

    [Fact]
    public async Task HasOverlapAsync_ShiftStartsExactlyWhenPreviousOvernightEnds_ReturnsFalse()
    {
        await using var context = CreateInMemoryContext();
        context.Shifts.Add(new Shift
        {
            EmployeeId = 1,
            Date = new DateOnly(2027, 1, 10),
            StartTime = new TimeOnly(22, 0),
            EndTime = new TimeOnly(6, 0)
        });
        await context.SaveChangesAsync();

        var service = new ShiftOverlapService(context);

        var hasOverlap = await service.HasOverlapAsync(
            employeeId: 1,
            date: new DateOnly(2027, 1, 11),
            startTime: new TimeOnly(6, 0),
            endTime: new TimeOnly(12, 0));

        Assert.False(hasOverlap);
    }

    [Fact]
    public async Task HasOverlapAsync_NewOvernightShiftInvadesNextDayShift_ReturnsTrue()
    {
        await using var context = CreateInMemoryContext();
        context.Shifts.Add(new Shift
        {
            EmployeeId = 1,
            Date = new DateOnly(2027, 1, 11),
            StartTime = new TimeOnly(4, 0),
            EndTime = new TimeOnly(8, 0)
        });
        await context.SaveChangesAsync();

        var service = new ShiftOverlapService(context);

        var hasOverlap = await service.HasOverlapAsync(
            employeeId: 1,
            date: new DateOnly(2027, 1, 10),
            startTime: new TimeOnly(22, 0),
            endTime: new TimeOnly(6, 0));

        Assert.True(hasOverlap);
    }

    [Fact]
    public async Task HasOverlapAsync_SameScheduleDifferentEmployee_ReturnsFalse()
    {
        await using var context = CreateInMemoryContext();
        context.Shifts.Add(new Shift
        {
            EmployeeId = 1,
            Date = new DateOnly(2027, 1, 10),
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(16, 0)
        });
        await context.SaveChangesAsync();

        var service = new ShiftOverlapService(context);

        var hasOverlap = await service.HasOverlapAsync(
            employeeId: 2,
            date: new DateOnly(2027, 1, 10),
            startTime: new TimeOnly(8, 0),
            endTime: new TimeOnly(16, 0));

        Assert.False(hasOverlap);
    }

    [Fact]
    public async Task HasOverlapAsync_UpdatingShift_ExcludesSelfFromConflict()
    {
        await using var context = CreateInMemoryContext();
        var shift = new Shift
        {
            EmployeeId = 1,
            Date = new DateOnly(2027, 1, 10),
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(12, 0)
        };
        context.Shifts.Add(shift);
        await context.SaveChangesAsync();

        var service = new ShiftOverlapService(context);

        var hasOverlap = await service.HasOverlapAsync(
            employeeId: 1,
            date: new DateOnly(2027, 1, 10),
            startTime: new TimeOnly(8, 30),
            endTime: new TimeOnly(12, 0),
            excludeShiftId: shift.Id);

        Assert.False(hasOverlap);
    }

    [Fact]
    public async Task HasOverlapAsync_UpdatingShiftIntoAnotherShift_ReturnsTrue()
    {
        await using var context = CreateInMemoryContext();
        var first = new Shift
        {
            EmployeeId = 1,
            Date = new DateOnly(2027, 1, 10),
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(12, 0)
        };
        var second = new Shift
        {
            EmployeeId = 1,
            Date = new DateOnly(2027, 1, 10),
            StartTime = new TimeOnly(12, 0),
            EndTime = new TimeOnly(16, 0)
        };
        context.Shifts.AddRange(first, second);
        await context.SaveChangesAsync();

        var service = new ShiftOverlapService(context);

        var hasOverlap = await service.HasOverlapAsync(
            employeeId: 1,
            date: new DateOnly(2027, 1, 10),
            startTime: new TimeOnly(8, 30),
            endTime: new TimeOnly(12, 30),
            excludeShiftId: first.Id);

        Assert.True(hasOverlap);
    }

    [Fact]
    public async Task HasOverlapAsync_MinDateBoundary_DoesNotThrow()
    {
        await using var context = CreateInMemoryContext();
        var service = new ShiftOverlapService(context);

        var hasOverlap = await service.HasOverlapAsync(
            employeeId: 1,
            date: DateOnly.MinValue,
            startTime: new TimeOnly(8, 0),
            endTime: new TimeOnly(12, 0));

        Assert.False(hasOverlap);
    }
}