using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Data;
using ShiftManager.Api.Models;
using ShiftManager.Api.Services;

namespace ShiftManager.Tests;

public class ShiftExcelServiceTests
{
    private static AppDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new AppDbContext(options);
    }

    private static MemoryStream BuildExcelStream(string[] headers, params string[][] rows)
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Turnos");

        for (var col = 0; col < headers.Length; col++)
            worksheet.Cell(1, col + 1).Value = headers[col];

        for (var row = 0; row < rows.Length; row++)
        {
            for (var col = 0; col < rows[row].Length; col++)
                worksheet.Cell(row + 2, col + 1).Value = rows[row][col];
        }

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    [Fact]
    public async Task ImportShiftsAsync_MixedRows_ImportsValidAndReportsAllErrors()
    {
        await using var context = CreateInMemoryContext();
        var employee = new Employee
        {
            Name = "Carlos Méndez",
            Email = "carlos@prosegur.com",
            CountryCode = "ES"
        };
        context.Employees.Add(employee);
        await context.SaveChangesAsync();

        // Turno noturno já existente no banco (dia 09 22:00 -> dia 10 06:00)
        context.Shifts.Add(new Shift
        {
            EmployeeId = employee.Id,
            Date = new DateOnly(2027, 3, 9),
            StartTime = new TimeOnly(22, 0),
            EndTime = new TimeOnly(6, 0)
        });
        await context.SaveChangesAsync();

        using var stream = BuildExcelStream(
            ["Email", "Fecha", "HoraInicio", "HoraFin"],
            ["carlos@prosegur.com", "2027-03-10", "08:00", "16:00"],  // Linha 2: válida
            ["carlos@prosegur.com", "2027-03-10", "15:00", "20:00"],  // Linha 3: solape com linha 2
            ["carlos@prosegur.com", "2027-03-10", "05:00", "07:00"],  // Linha 4: solape com noturno do banco
            ["nadie@prosegur.com", "2027-03-11", "08:00", "16:00"],   // Linha 5: colaborador inexistente
            ["carlos@prosegur.com", "2027-03-11", "08:00", "08:00"]   // Linha 6: duração zero
        );

        var service = new ShiftExcelService(context);
        var result = await service.ImportShiftsAsync(stream);

        Assert.Equal(5, result.TotalRows);
        Assert.Equal(1, result.ImportedCount);
        Assert.Equal(4, result.FailedCount);
        Assert.Single(result.ImportedShifts);
        Assert.Equal(new DateOnly(2027, 3, 10), result.ImportedShifts[0].Date);
        Assert.Equal([3, 4, 5, 6], result.Errors.Select(e => e.RowNumber).ToArray());
        Assert.Equal(2, await context.Shifts.CountAsync());
    }

    [Fact]
    public async Task ImportShiftsAsync_OvernightShiftInFile_BlocksOverlapAndAllowsAdjacentNextDay()
    {
        await using var context = CreateInMemoryContext();
        context.Employees.Add(new Employee
        {
            Name = "Ana Silva",
            Email = "ana@prosegur.com",
            CountryCode = "BR"
        });
        await context.SaveChangesAsync();

        using var stream = BuildExcelStream(
            ["Email", "Fecha", "HoraInicio", "HoraFin"],
            ["ana@prosegur.com", "2027-03-10", "22:00", "06:00"], // Linha 2: noturno válido
            ["ana@prosegur.com", "2027-03-11", "05:00", "10:00"], // Linha 3: invade a madrugada da linha 2
            ["ana@prosegur.com", "2027-03-11", "06:00", "12:00"]  // Linha 4: colado no fim do noturno (válido)
        );

        var service = new ShiftExcelService(context);
        var result = await service.ImportShiftsAsync(stream);

        Assert.Equal(3, result.TotalRows);
        Assert.Equal(2, result.ImportedCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Equal(3, Assert.Single(result.Errors).RowNumber);
    }

    [Fact]
    public async Task ImportShiftsAsync_MissingRequiredHeaders_ThrowsInvalidDataException()
    {
        await using var context = CreateInMemoryContext();
        using var stream = BuildExcelStream(
            ["Email", "Fecha", "HoraInicio"], // Falta HoraFin
            ["carlos@prosegur.com", "2027-03-10", "08:00"]
        );

        var service = new ShiftExcelService(context);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.ImportShiftsAsync(stream));
    }

    [Fact]
    public async Task ImportShiftsAsync_CorruptedFile_ThrowsInvalidDataException()
    {
        await using var context = CreateInMemoryContext();
        using var stream = new MemoryStream("esto no es un archivo xlsx"u8.ToArray());

        var service = new ShiftExcelService(context);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.ImportShiftsAsync(stream));
    }

    [Fact]
    public async Task ExportShiftsAsync_WithDateRange_ExportsOnlyMatchingShifts()
    {
        await using var context = CreateInMemoryContext();
        var employee = new Employee
        {
            Name = "Carlos Méndez",
            Email = "carlos@prosegur.com",
            CountryCode = "ES"
        };
        context.Employees.Add(employee);
        await context.SaveChangesAsync();

        context.Shifts.AddRange(
            new Shift { EmployeeId = employee.Id, Date = new DateOnly(2027, 1, 5), StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0) },
            new Shift { EmployeeId = employee.Id, Date = new DateOnly(2027, 1, 10), StartTime = new TimeOnly(9, 0), EndTime = new TimeOnly(17, 0) },
            new Shift { EmployeeId = employee.Id, Date = new DateOnly(2027, 1, 20), StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0) }
        );
        await context.SaveChangesAsync();

        var service = new ShiftExcelService(context);
        var bytes = await service.ExportShiftsAsync(
            from: new DateOnly(2027, 1, 8),
            to: new DateOnly(2027, 1, 15));

        using var resultStream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(resultStream);
        var sheet = workbook.Worksheet("Turnos");

        Assert.Equal(2, sheet.LastRowUsed()!.RowNumber()); // Cabeçalho + 1 turno filtrado
        Assert.Equal("Carlos Méndez", sheet.Cell(2, 1).GetString());
        Assert.Equal("carlos@prosegur.com", sheet.Cell(2, 2).GetString());
        Assert.Equal("ES", sheet.Cell(2, 3).GetString());
        Assert.Equal("2027-01-10", sheet.Cell(2, 4).GetString());
        Assert.Equal("09:00", sheet.Cell(2, 5).GetString());
        Assert.Equal("17:00", sheet.Cell(2, 6).GetString());
    }
}