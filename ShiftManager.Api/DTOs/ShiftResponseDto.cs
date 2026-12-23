namespace ShiftManager.Api.DTOs;

public record ShiftResponseDto(
    int Id,
    int EmployeeId,
    string EmployeeName,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime)
{
    public bool IsHoliday { get; init; }
    public string? HolidayName { get; init; }
}