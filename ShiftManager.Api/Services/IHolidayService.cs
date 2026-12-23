using ShiftManager.Api.DTOs;

namespace ShiftManager.Api.Services;

public interface IHolidayService
{
    Task<HolidayLookupResultDto> GetPublicHolidaysAsync(
        string countryCode,
        int year,
        CancellationToken cancellationToken = default);
}