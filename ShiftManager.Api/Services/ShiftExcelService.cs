using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using ShiftManager.Api.Data;
using ShiftManager.Api.DTOs;
using ShiftManager.Api.Models;

namespace ShiftManager.Api.Services;

public class ShiftExcelService : IShiftExcelService
{
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy"];

    private readonly AppDbContext _context;

    public ShiftExcelService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<ShiftImportResultDto> ImportShiftsAsync(Stream fileStream)
    {
        using var workbook = OpenWorkbook(fileStream);
        var worksheet = workbook.Worksheets.FirstOrDefault()
            ?? throw new InvalidDataException("El archivo Excel no contiene hojas.");

        var lastRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;
        if (lastRow == 0)
            throw new InvalidDataException("El archivo Excel está vacío.");

        var headers = ReadHeaderColumns(worksheet.Row(1));

        var employeesByEmail = await _context.Employees
            .AsNoTracking()
            .ToDictionaryAsync(e => e.Email.ToLowerInvariant(), e => e);

        var parsedRows = new List<ParsedShiftRow>();
        var errors = new List<ShiftImportRowErrorDto>();
        var totalRows = 0;

        for (var rowNumber = 2; rowNumber <= lastRow; rowNumber++)
        {
            var row = worksheet.Row(rowNumber);
            if (IsRowEmpty(row, headers))
                continue;

            totalRows++;

            if (!TryParseRow(row, rowNumber, headers, employeesByEmail, out var parsed, out var errorReason))
            {
                errors.Add(new ShiftImportRowErrorDto(rowNumber, errorReason!));
                continue;
            }

            parsedRows.Add(parsed!);
        }

        var existingRanges = await LoadExistingRangesAsync(parsedRows);
        var shiftsToInsert = new List<(Shift Shift, string EmployeeName)>();

        foreach (var candidate in parsedRows)
        {
            var newRange = ShiftOverlapService.BuildRange(candidate.Date, candidate.StartTime, candidate.EndTime);

            if (!existingRanges.TryGetValue(candidate.Employee.Id, out var employeeRanges))
            {
                employeeRanges = [];
                existingRanges[candidate.Employee.Id] = employeeRanges;
            }

            if (employeeRanges.Any(existing => ShiftOverlapService.RangesOverlap(newRange, existing)))
            {
                errors.Add(new ShiftImportRowErrorDto(
                    candidate.RowNumber,
                    "El turno se solapa con otro turno existente o con una fila anterior del archivo."));
                continue;
            }

            employeeRanges.Add(newRange);

            shiftsToInsert.Add((
                new Shift
                {
                    EmployeeId = candidate.Employee.Id,
                    Date = candidate.Date,
                    StartTime = candidate.StartTime,
                    EndTime = candidate.EndTime
                },
                candidate.Employee.Name));
        }

        if (shiftsToInsert.Count > 0)
        {
            _context.Shifts.AddRange(shiftsToInsert.Select(x => x.Shift));
            await _context.SaveChangesAsync();
        }

        var importedDtos = shiftsToInsert
            .Select(x => new ShiftResponseDto(
                x.Shift.Id,
                x.Shift.EmployeeId,
                x.EmployeeName,
                x.Shift.Date,
                x.Shift.StartTime,
                x.Shift.EndTime))
            .ToList();

        var orderedErrors = errors
            .OrderBy(e => e.RowNumber)
            .ToList();

        return new ShiftImportResultDto(
            TotalRows: totalRows,
            ImportedCount: importedDtos.Count,
            FailedCount: orderedErrors.Count,
            ImportedShifts: importedDtos,
            Errors: orderedErrors);
    }

    public async Task<byte[]> ExportShiftsAsync(DateOnly? from, DateOnly? to)
    {
        var query = _context.Shifts
            .AsNoTracking()
            .Include(s => s.Employee)
            .AsQueryable();

        if (from.HasValue)
            query = query.Where(s => s.Date >= from.Value);

        if (to.HasValue)
            query = query.Where(s => s.Date <= to.Value);

        var shifts = await query
            .OrderBy(s => s.Date)
            .ThenBy(s => s.StartTime)
            .ThenBy(s => s.Employee.Name)
            .ToListAsync();

        using var workbook = new XLWorkbook();
        var worksheet = workbook.Worksheets.Add("Turnos");

        worksheet.Cell(1, 1).Value = "Colaborador";
        worksheet.Cell(1, 2).Value = "Email";
        worksheet.Cell(1, 3).Value = "País";
        worksheet.Cell(1, 4).Value = "Fecha";
        worksheet.Cell(1, 5).Value = "HoraInicio";
        worksheet.Cell(1, 6).Value = "HoraFin";

        worksheet.Range(1, 1, 1, 6).Style.Font.Bold = true;

        for (var i = 0; i < shifts.Count; i++)
        {
            var row = i + 2;
            var shift = shifts[i];

            worksheet.Cell(row, 1).Value = shift.Employee.Name;
            worksheet.Cell(row, 2).Value = shift.Employee.Email;
            worksheet.Cell(row, 3).Value = shift.Employee.CountryCode;
            worksheet.Cell(row, 4).Value = shift.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            worksheet.Cell(row, 5).Value = shift.StartTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            worksheet.Cell(row, 6).Value = shift.EndTime.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        worksheet.Column(1).Width = 24;
        worksheet.Column(2).Width = 28;
        worksheet.Column(3).Width = 10;
        worksheet.Column(4).Width = 14;
        worksheet.Column(5).Width = 14;
        worksheet.Column(6).Width = 14;

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static XLWorkbook OpenWorkbook(Stream fileStream)
    {
        try
        {
            return new XLWorkbook(fileStream);
        }
        catch (Exception ex)
        {
            throw new InvalidDataException("El archivo no es un documento Excel (.xlsx) válido.", ex);
        }
    }

    private static HeaderColumns ReadHeaderColumns(IXLRow headerRow)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var cell in headerRow.CellsUsed())
        {
            var name = cell.GetString().Trim();
            if (!string.IsNullOrEmpty(name))
                map[name] = cell.Address.ColumnNumber;
        }

        if (!map.TryGetValue("Email", out var emailCol)
            || !map.TryGetValue("Fecha", out var dateCol)
            || !map.TryGetValue("HoraInicio", out var startCol)
            || !map.TryGetValue("HoraFin", out var endCol))
        {
            throw new InvalidDataException(
                "El archivo debe contener las columnas obligatorias: Email, Fecha, HoraInicio y HoraFin.");
        }

        return new HeaderColumns(emailCol, dateCol, startCol, endCol);
    }

    private static bool IsRowEmpty(IXLRow row, HeaderColumns headers) =>
        row.Cell(headers.Email).IsEmpty()
        && row.Cell(headers.Date).IsEmpty()
        && row.Cell(headers.StartTime).IsEmpty()
        && row.Cell(headers.EndTime).IsEmpty();

    private static bool TryParseRow(
        IXLRow row,
        int rowNumber,
        HeaderColumns headers,
        Dictionary<string, Employee> employeesByEmail,
        out ParsedShiftRow? parsed,
        out string? errorReason)
    {
        parsed = null;
        errorReason = null;

        var email = row.Cell(headers.Email).GetString().Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email))
        {
            errorReason = "El campo Email es obligatorio.";
            return false;
        }

        if (!employeesByEmail.TryGetValue(email, out var employee))
        {
            errorReason = $"No existe ningún colaborador con el email '{email}'.";
            return false;
        }

        if (!TryReadDate(row.Cell(headers.Date), out var date)
            || date == DateOnly.MinValue
            || date == DateOnly.MaxValue)
        {
            errorReason = "La fecha no es válida. Usa el formato AAAA-MM-DD o DD/MM/AAAA.";
            return false;
        }

        if (!TryReadTime(row.Cell(headers.StartTime), out var startTime))
        {
            errorReason = "La hora de inicio no es válida. Usa el formato HH:mm.";
            return false;
        }

        if (!TryReadTime(row.Cell(headers.EndTime), out var endTime))
        {
            errorReason = "La hora de fin no es válida. Usa el formato HH:mm.";
            return false;
        }

        if (!ShiftOverlapService.HasValidDuration(startTime, endTime))
        {
            errorReason = "La hora de inicio y la hora de fin no pueden ser iguales.";
            return false;
        }

        parsed = new ParsedShiftRow(rowNumber, employee, date, startTime, endTime);
        return true;
    }

    private static bool TryReadDate(IXLCell cell, out DateOnly date)
    {
        date = default;
        if (cell.IsEmpty())
            return false;

        if (cell.DataType == XLDataType.DateTime)
        {
            date = DateOnly.FromDateTime(cell.GetDateTime());
            return true;
        }

        var text = cell.GetString().Trim();
        return DateOnly.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
            || DateOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static bool TryReadTime(IXLCell cell, out TimeOnly time)
    {
        time = default;
        if (cell.IsEmpty())
            return false;

        if (cell.DataType == XLDataType.TimeSpan)
        {
            var span = cell.GetTimeSpan();
            if (span >= TimeSpan.Zero && span < TimeSpan.FromDays(1))
            {
                time = TimeOnly.FromTimeSpan(span);
                return true;
            }
            return false;
        }

        if (cell.DataType == XLDataType.DateTime)
        {
            time = TimeOnly.FromDateTime(cell.GetDateTime());
            return true;
        }

        if (cell.DataType == XLDataType.Number)
        {
            var fraction = cell.GetDouble();
            if (fraction >= 0 && fraction < 1)
            {
                time = TimeOnly.FromTimeSpan(TimeSpan.FromDays(fraction));
                return true;
            }
            return false;
        }

        var text = cell.GetString().Trim();
        return TimeOnly.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
    }

    private async Task<Dictionary<int, List<ShiftTimeRange>>> LoadExistingRangesAsync(List<ParsedShiftRow> parsedRows)
    {
        if (parsedRows.Count == 0)
            return [];

        var employeeIds = parsedRows.Select(r => r.Employee.Id).Distinct().ToList();
        var minDate = parsedRows.Min(r => r.Date);
        var maxDate = parsedRows.Max(r => r.Date);

        var windowStart = minDate == DateOnly.MinValue ? minDate : minDate.AddDays(-1);
        var windowEnd = maxDate == DateOnly.MaxValue ? maxDate : maxDate.AddDays(1);

        var existingShifts = await _context.Shifts
            .AsNoTracking()
            .Where(s => employeeIds.Contains(s.EmployeeId)
                     && s.Date >= windowStart
                     && s.Date <= windowEnd)
            .Select(s => new { s.EmployeeId, s.Date, s.StartTime, s.EndTime })
            .ToListAsync();

        return existingShifts
            .GroupBy(s => s.EmployeeId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(s => ShiftOverlapService.BuildRange(s.Date, s.StartTime, s.EndTime)).ToList());
    }

    private sealed record HeaderColumns(int Email, int Date, int StartTime, int EndTime);

    private sealed record ParsedShiftRow(
        int RowNumber,
        Employee Employee,
        DateOnly Date,
        TimeOnly StartTime,
        TimeOnly EndTime);
}