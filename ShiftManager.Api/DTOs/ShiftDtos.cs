using System.ComponentModel.DataAnnotations;

namespace ShiftManager.Api.DTOs;

public record ShiftResponseDto(
    int Id,
    int EmployeeId,
    string EmployeeName,
    DateOnly Date,
    TimeOnly StartTime,
    TimeOnly EndTime
);

public record CreateShiftDto(
    [Required] int? EmployeeId,
    [Required] DateOnly? Date,
    [Required] TimeOnly? StartTime,
    [Required] TimeOnly? EndTime
);

public record UpdateShiftDto(
    [Required] int? EmployeeId,
    [Required] DateOnly? Date,
    [Required] TimeOnly? StartTime,
    [Required] TimeOnly? EndTime
);