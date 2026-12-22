using System.ComponentModel.DataAnnotations;

namespace ShiftManager.Api.DTOs;

public record EmployeeResponseDto(
    int Id,
    string Name,
    string Email,
    string CountryCode
);

public record CreateEmployeeDto(
    [Required, MaxLength(150)] string Name,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [Required, StringLength(2, MinimumLength = 2)] string CountryCode
);

public record UpdateEmployeeDto(
    [Required, MaxLength(150)] string Name,
    [Required, EmailAddress, MaxLength(200)] string Email,
    [Required, StringLength(2, MinimumLength = 2)] string CountryCode
);