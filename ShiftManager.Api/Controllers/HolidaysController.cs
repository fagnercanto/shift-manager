using Microsoft.AspNetCore.Mvc;
using ShiftManager.Api.DTOs;
using ShiftManager.Api.Services;

namespace ShiftManager.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HolidaysController : ControllerBase
{
    private readonly IHolidayService _holidayService;

    public HolidaysController(IHolidayService holidayService)
    {
        _holidayService = holidayService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(HolidayLookupResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<HolidayLookupResultDto>> GetPublicHolidays(
        [FromQuery] string? countryCode,
        [FromQuery] int? year,
        CancellationToken cancellationToken)
    {
        var normalized = countryCode?.Trim() ?? string.Empty;
        if (normalized.Length != 2 || !normalized.All(char.IsLetter))
            return BadRequest(new { message = "El código de país debe tener 2 letras ISO (por ejemplo: ES, BR, AR)." });

        var targetYear = year ?? DateTime.UtcNow.Year;
        if (targetYear < 1900 || targetYear > 2100)
            return BadRequest(new { message = "El año debe estar entre 1900 y 2100." });

        var result = await _holidayService.GetPublicHolidaysAsync(normalized, targetYear, cancellationToken);
        return Ok(result);
    }
}