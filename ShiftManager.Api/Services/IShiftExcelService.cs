using ShiftManager.Api.DTOs;

namespace ShiftManager.Api.Services;

public interface IShiftExcelService
{
    Task<ShiftImportResultDto> ImportShiftsAsync(Stream fileStream);
    Task<byte[]> ExportShiftsAsync(DateOnly? from, DateOnly? to);
}