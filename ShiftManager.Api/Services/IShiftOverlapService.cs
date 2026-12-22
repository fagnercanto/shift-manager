namespace ShiftManager.Api.Services;

public interface IShiftOverlapService
{
    Task<bool> HasOverlapAsync(
        int employeeId,
        DateOnly date,
        TimeOnly startTime,
        TimeOnly endTime,
        int? excludeShiftId = null);
}