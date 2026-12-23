using System.ComponentModel.DataAnnotations;

namespace ShiftManager.Api.DTOs;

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