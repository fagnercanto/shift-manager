namespace ShiftManager.Api.DTOs;

public record ShiftImportRowErrorDto(
    int RowNumber,
    string Reason
);

public record ShiftImportResultDto(
    int TotalRows,
    int ImportedCount,
    int FailedCount,
    IReadOnlyList<ShiftResponseDto> ImportedShifts,
    IReadOnlyList<ShiftImportRowErrorDto> Errors
);