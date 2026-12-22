using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Data;

namespace ShiftManager.Api.Services;

public readonly record struct ShiftTimeRange(DateTime Start, DateTime End);

public class ShiftOverlapService : IShiftOverlapService
{
    private readonly AppDbContext _context;

    public ShiftOverlapService(AppDbContext context)
    {
        _context = context;
    }

    public static bool HasValidDuration(TimeOnly startTime, TimeOnly endTime)
        => startTime != endTime;

    public static bool CrossesMidnight(TimeOnly startTime, TimeOnly endTime)
        => endTime < startTime;

    public static ShiftTimeRange BuildRange(DateOnly date, TimeOnly startTime, TimeOnly endTime)
    {
        var start = date.ToDateTime(startTime);
        var endDate = CrossesMidnight(startTime, endTime) ? date.AddDays(1) : date;
        var end = endDate.ToDateTime(endTime);

        return new ShiftTimeRange(start, end);
    }

    public static bool RangesOverlap(ShiftTimeRange first, ShiftTimeRange second)
        => first.Start < second.End && second.Start < first.End;

    public async Task<bool> HasOverlapAsync(
        int employeeId,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        int? excludeShiftId = null)
    {
        var newRange = BuildRange(date, startTime, endTime);
        var minDate = date == DateOnly.MinValue ? date : date.AddDays(-1);
        var maxDate = date == DateOnly.MaxValue ? date : date.AddDays(1);

        var query = _context.Shifts
            .AsNoTracking()
            .Where(s => s.EmployeeId == employeeId
                     && s.Date >= minDate
                     && s.Date <= maxDate);

        if (excludeShiftId.HasValue)
            query = query.Where(s => s.Id != excludeShiftId.Value);

        var nearbyShifts = await query
            .Select(s => new { s.Date, s.StartTime, s.EndTime })
            .ToListAsync();

        return nearbyShifts.Any(s =>
            RangesOverlap(newRange, BuildRange(s.Date, s.StartTime, s.EndTime)));
    }
}