using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Data;
using ShiftManager.Api.DTOs;
using ShiftManager.Api.Models;

namespace ShiftManager.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ShiftsController : ControllerBase
{
    private readonly AppDbContext _context;

    public ShiftsController(AppDbContext context)
    {
        _context = context;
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

        return Ok(shifts);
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

        return Ok(shift);
    }

    [HttpPost]
    public async Task<ActionResult<ShiftResponseDto>> Create(CreateShiftDto dto)
    {
        if (dto.StartTime == dto.EndTime)
            return BadRequest(new { message = "La hora de inicio y la hora de fin no pueden ser iguales." });

        var employee = await _context.Employees.FindAsync(dto.EmployeeId);
        if (employee is null)
            return BadRequest(new { message = "El colaborador especificado no existe." });

        var shift = new Shift
        {
            EmployeeId = dto.EmployeeId,
            Date = dto.Date,
            StartTime = dto.StartTime,
            EndTime = dto.EndTime
        };

        _context.Shifts.Add(shift);
        await _context.SaveChangesAsync();

        var response = new ShiftResponseDto(
            shift.Id,
            shift.EmployeeId,
            employee.Name,
            shift.Date,
            shift.StartTime,
            shift.EndTime);

        return CreatedAtAction(nameof(GetById), new { id = shift.Id }, response);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ShiftResponseDto>> Update(int id, UpdateShiftDto dto)
    {
        if (dto.StartTime == dto.EndTime)
            return BadRequest(new { message = "La hora de inicio y la hora de fin no pueden ser iguales." });

        var shift = await _context.Shifts.FindAsync(id);
        if (shift is null)
            return NotFound(new { message = "Turno no encontrado." });

        var employee = await _context.Employees.FindAsync(dto.EmployeeId);
        if (employee is null)
            return BadRequest(new { message = "El colaborador especificado no existe." });

        shift.EmployeeId = dto.EmployeeId;
        shift.Date = dto.Date;
        shift.StartTime = dto.StartTime;
        shift.EndTime = dto.EndTime;

        await _context.SaveChangesAsync();

        var response = new ShiftResponseDto(
            shift.Id,
            shift.EmployeeId,
            employee.Name,
            shift.Date,
            shift.StartTime,
            shift.EndTime);

        return Ok(response);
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
}