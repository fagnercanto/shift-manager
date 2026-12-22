using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Data;
using ShiftManager.Api.DTOs;
using ShiftManager.Api.Models;

namespace ShiftManager.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EmployeesController : ControllerBase
{
    private readonly AppDbContext _context;

    public EmployeesController(AppDbContext context)
    {
        _context = context;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<EmployeeResponseDto>>> GetAll()
    {
        var employees = await _context.Employees
            .AsNoTracking()
            .OrderBy(e => e.Name)
            .Select(e => new EmployeeResponseDto(e.Id, e.Name, e.Email, e.CountryCode))
            .ToListAsync();

        return Ok(employees);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<EmployeeResponseDto>> GetById(int id)
    {
        var employee = await _context.Employees
            .AsNoTracking()
            .Where(e => e.Id == id)
            .Select(e => new EmployeeResponseDto(e.Id, e.Name, e.Email, e.CountryCode))
            .FirstOrDefaultAsync();

        if (employee is null)
            return NotFound(new { message = "Colaborador no encontrado." });

        return Ok(employee);
    }

    [HttpPost]
    public async Task<ActionResult<EmployeeResponseDto>> Create(CreateEmployeeDto dto)
    {
        var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
        var emailExists = await _context.Employees.AnyAsync(e => e.Email == normalizedEmail);

        if (emailExists)
            return Conflict(new { message = "Ya existe un colaborador con este correo electrónico." });

        var employee = new Employee
        {
            Name = dto.Name.Trim(),
            Email = normalizedEmail,
            CountryCode = dto.CountryCode.Trim().ToUpperInvariant()
        };

        _context.Employees.Add(employee);
        await _context.SaveChangesAsync();

        var response = new EmployeeResponseDto(employee.Id, employee.Name, employee.Email, employee.CountryCode);
        return CreatedAtAction(nameof(GetById), new { id = employee.Id }, response);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<EmployeeResponseDto>> Update(int id, UpdateEmployeeDto dto)
    {
        var employee = await _context.Employees.FindAsync(id);
        if (employee is null)
            return NotFound(new { message = "Colaborador no encontrado." });

        var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
        var emailInUse = await _context.Employees.AnyAsync(e => e.Email == normalizedEmail && e.Id != id);

        if (emailInUse)
            return Conflict(new { message = "Ya existe otro colaborador con este correo electrónico." });

        employee.Name = dto.Name.Trim();
        employee.Email = normalizedEmail;
        employee.CountryCode = dto.CountryCode.Trim().ToUpperInvariant();

        await _context.SaveChangesAsync();

        var response = new EmployeeResponseDto(employee.Id, employee.Name, employee.Email, employee.CountryCode);
        return Ok(response);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var employee = await _context.Employees.FindAsync(id);
        if (employee is null)
            return NotFound(new { message = "Colaborador no encontrado." });

        _context.Employees.Remove(employee);
        await _context.SaveChangesAsync();

        return NoContent();
    }
}