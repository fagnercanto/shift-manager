using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Data;
using ShiftManager.Api.DTOs;
using ShiftManager.Api.Models;
using ShiftManager.Api.Services;

namespace ShiftManager.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ShiftsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IShiftOverlapService _overlapService;
    private readonly IShiftExcelService _excelService;
    private readonly IHolidayService _holidayService;
    public ShiftsController(AppDbContext context, IShiftOverlapService overlapService, IShiftExcelService excelService, IHolidayService holidayService)
    {
        _context = context;
        _overlapService = overlapService;
        _excelService = excelService;
        _holidayService = holidayService;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<ShiftResponseDto>>> GetAll(
        [FromQuery] int? employeeId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to)
    {
        var query = _context.Shifts
            .AsNoTracking()
            .Include(s => s.Employee)
            .AsQueryable();

        if (employeeId.HasValue)
            query = query.Where(s => s.EmployeeId == employeeId.Value);

        if (from.HasValue)
            query = query.Where(s => s.Date >= from.Value);

        if (to.HasValue)
            query = query.Where(s => s.Date <= to.Value);

        var shifts = await query
            .OrderBy(s => s.Date)
            .ThenBy(s => s.StartTime)
            .Select(s => new ShiftResponseDto(
                s.Id,
                s.EmployeeId,
                s.Employee.Name,
                s.Date,
                s.StartTime,
                s.EndTime))
            .ToListAsync();

        var enrichedShifts = await EnrichWithHolidaysAsync(shifts, HttpContext.RequestAborted);
        return Ok(enrichedShifts);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ShiftResponseDto>> GetById(int id)
    {
        var shift = await _context.Shifts
            .AsNoTracking()
            .Include(s => s.Employee)
            .Where(s => s.Id == id)
            .Select(s => new ShiftResponseDto(
                s.Id,
                s.EmployeeId,
                s.Employee.Name,
                s.Date,
                s.StartTime,
                s.EndTime))
            .FirstOrDefaultAsync();

        if (shift is null)
            return NotFound(new { message = "Turno no encontrado." });
        var enrichedShift = (await EnrichWithHolidaysAsync([shift], HttpContext.RequestAborted))[0];
        return Ok(enrichedShift);
    }

    [HttpPost]
    [ProducesResponseType(typeof(ShiftResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ShiftResponseDto>> Create(CreateShiftDto dto)
    {
        var (validated, error) = await ValidateShiftAsync(
            dto.EmployeeId, dto.Date, dto.StartTime, dto.EndTime);

        if (validated is null)
            return error!;

        var shift = new Shift
        {
            EmployeeId = validated.Employee.Id,
            Date = validated.Date,
            StartTime = validated.StartTime,
            EndTime = validated.EndTime
        };

        _context.Shifts.Add(shift);
        await _context.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = shift.Id }, ToResponseDto(shift, validated.Employee.Name));
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ShiftResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ShiftResponseDto>> Update(int id, UpdateShiftDto dto)
    {
        var shift = await _context.Shifts.FindAsync(id);
        if (shift is null)
            return NotFound(new { message = "Turno no encontrado." });

        var (validated, error) = await ValidateShiftAsync(
            dto.EmployeeId, dto.Date, dto.StartTime, dto.EndTime, excludeShiftId: id);

        if (validated is null)
            return error!;

        shift.EmployeeId = validated.Employee.Id;
        shift.Date = validated.Date;
        shift.StartTime = validated.StartTime;
        shift.EndTime = validated.EndTime;

        await _context.SaveChangesAsync();

        return Ok(ToResponseDto(shift, validated.Employee.Name));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var shift = await _context.Shifts.FindAsync(id);
        if (shift is null)
            return NotFound(new { message = "Turno no encontrado." });

        _context.Shifts.Remove(shift);
        await _context.SaveChangesAsync();

        return NoContent();
    }

    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ShiftImportResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ShiftImportResultDto>> Import(IFormFile? file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { message = "Debe seleccionar un archivo Excel (.xlsx)." });

        if (!Path.GetExtension(file.FileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = "Solo se permiten archivos con extensión .xlsx." });

        try
        {
            await using var stream = file.OpenReadStream();
            var result = await _excelService.ImportShiftsAsync(stream);
            return Ok(result);
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Export(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to)
    {
        if (from.HasValue && to.HasValue && from.Value > to.Value)
            return BadRequest(new { message = "La fecha 'from' no puede ser posterior a la fecha 'to'." });

        var content = await _excelService.ExportShiftsAsync(from, to);
        var fileName = $"Turnos_Exportados_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx";

        return File(
            content,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }
    private async Task<(ValidatedShift? Data, ActionResult? Error)> ValidateShiftAsync(
        int? employeeId,
        DateOnly? date,
        TimeOnly? startTime,
        TimeOnly? endTime,
        int? excludeShiftId = null)
    {
        if (employeeId is null || date is null || startTime is null || endTime is null)
            return (null, BadRequest(new { message = "Todos los campos del turno son obligatorios." }));

        var validEmployeeId = employeeId.Value;
        var validDate = date.Value;
        var validStartTime = startTime.Value;
        var validEndTime = endTime.Value;

        if (validDate == DateOnly.MinValue || validDate == DateOnly.MaxValue)
            return (null, BadRequest(new { message = "La fecha especificada no es válida." }));

        if (!ShiftOverlapService.HasValidDuration(validStartTime, validEndTime))
            return (null, BadRequest(new { message = "La hora de inicio y la hora de fin no pueden ser iguales." }));

        var employee = await _context.Employees.FindAsync(validEmployeeId);
        if (employee is null)
            return (null, BadRequest(new { message = "El colaborador especificado no existe." }));

        var hasOverlap = await _overlapService.HasOverlapAsync(
            validEmployeeId, validDate, validStartTime, validEndTime, excludeShiftId);

        if (hasOverlap)
            return (null, Conflict(new { message = "El turno se solapa con otro turno existente del colaborador." }));

        return (new ValidatedShift(employee, validDate, validStartTime, validEndTime), null);
    }

    private static ShiftResponseDto ToResponseDto(Shift shift, string employeeName) =>
        new(shift.Id, shift.EmployeeId, employeeName, shift.Date, shift.StartTime, shift.EndTime);

    private sealed record ValidatedShift(
        Employee Employee,
        DateOnly Date,
        TimeOnly StartTime,
        TimeOnly EndTime);

    private async Task<List<ShiftResponseDto>> EnrichWithHolidaysAsync(
    IReadOnlyList<ShiftResponseDto> shifts,
    CancellationToken cancellationToken = default)
    {
        if (shifts.Count == 0)
            return [];

        var employeeIds = shifts.Select(s => s.EmployeeId).Distinct().ToList();

        var countriesByEmployee = await _context.Employees
            .AsNoTracking()
            .Where(e => employeeIds.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.CountryCode, cancellationToken);

        var pairs = shifts
            .Where(s => countriesByEmployee.ContainsKey(s.EmployeeId))
            .Select(s => (CountryCode: countriesByEmployee[s.EmployeeId], s.Date.Year))
            .Distinct()
            .ToList();

        var lookupTasks = pairs.Select(async pair =>
        {
            var result = await _holidayService.GetPublicHolidaysAsync(
                pair.CountryCode,
                pair.Year,
                cancellationToken);

            var byDate = result.Holidays
                .GroupBy(h => h.Date)
                .ToDictionary(
                    g => g.Key,
                    g => string.Join(" / ", g.Select(x => x.LocalName).Distinct()));

            return (pair.CountryCode, pair.Year, ByDate: byDate);
        });

        var holidayMaps = (await Task.WhenAll(lookupTasks))
            .ToDictionary(x => (x.CountryCode, x.Year), x => x.ByDate);

        return shifts.Select(shift =>
        {
            if (!countriesByEmployee.TryGetValue(shift.EmployeeId, out var countryCode))
                return shift;

            if (!holidayMaps.TryGetValue((countryCode, shift.Date.Year), out var byDate))
                return shift;

            if (!byDate.TryGetValue(shift.Date, out var holidayName))
                return shift;

            return shift with
            {
                IsHoliday = true,
                HolidayName = holidayName
            };
        }).ToList();
    }

}