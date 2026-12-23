export interface Employee {
  id: number;
  name: string;
  email: string;
  countryCode: string;
}

export interface CreateEmployeeRequest {
  name: string;
  email: string;
  countryCode: string;
}

export interface UpdateEmployeeRequest {
  name: string;
  email: string;
  countryCode: string;
}

export interface Shift {
  id: number;
  employeeId: number;
  employeeName: string;
  date: string;       // YYYY-MM-DD
  startTime: string;  // HH:mm:ss
  endTime: string;    // HH:mm:ss
  isHoliday: boolean;
  holidayName: string | null;
}

export interface CreateShiftRequest {
  employeeId: number;
  date: string;       // YYYY-MM-DD
  startTime: string;  // HH:mm
  endTime: string;    // HH:mm
}

export interface UpdateShiftRequest {
  employeeId: number;
  date: string;
  startTime: string;
  endTime: string;
}

export interface ShiftImportRowError {
  rowNumber: number;
  reason: string;
}

export interface ShiftImportResult {
  totalRows: number;
  importedCount: number;
  failedCount: number;
  importedShifts: Shift[];
  errors: ShiftImportRowError[];
}

export interface Holiday {
  date: string;
  localName: string;
  name: string;
  countryCode: string;
}

export interface HolidayLookupResult {
  countryCode: string;
  year: number;
  isAvailable: boolean;
  holidays: Holiday[];
}