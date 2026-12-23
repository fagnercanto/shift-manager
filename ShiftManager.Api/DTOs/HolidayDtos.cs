namespace ShiftManager.Api.DTOs;

public record HolidayDto(
    DateOnly Date,
    string LocalName,
    string Name,
    string CountryCode
);

public record HolidayLookupResultDto(
    string CountryCode,
    int Year,
    bool IsAvailable,
    IReadOnlyList<HolidayDto> Holidays
);