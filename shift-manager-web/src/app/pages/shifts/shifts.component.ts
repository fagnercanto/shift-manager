import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import {
  Employee,
  Shift,
  ShiftImportResult
} from '../../models/shift-manager.models';
import { EmployeeService } from '../../services/employee.service';
import { HolidayService } from '../../services/holiday.service';
import { ShiftService } from '../../services/shift.service';
import { extractApiErrorMessage } from '../../utils/http-error.util';

@Component({
  selector: 'app-shifts',
  standalone: true,
  imports: [ReactiveFormsModule],
  templateUrl: './shifts.component.html',
  styles: [`
    .alert-warning {
      background: var(--holiday-bg);
      color: var(--holiday-text);
      border: 1px solid #f0d57a;
    }

    .excel-toolbar {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      justify-content: space-between;
      gap: 14px;
    }

    .file-upload-group {
      display: flex;
      flex-wrap: wrap;
      align-items: center;
      gap: 10px;
    }

    .import-report {
      margin-top: 16px;
      padding-top: 16px;
      border-top: 1px solid var(--border);
    }

    .import-stats {
      display: flex;
      flex-wrap: wrap;
      gap: 10px;
      margin-bottom: 12px;
    }

    .error-list {
      margin: 8px 0 0;
      padding-left: 20px;
      color: var(--danger);
      font-size: 0.9rem;
    }

    .error-list li {
      margin-bottom: 4px;
    }

    .muted-note {
      font-size: 0.85rem;
      color: var(--muted);
      margin-top: 8px;
    }
  `]
})
export class ShiftsComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly shiftService = inject(ShiftService);
  private readonly employeeService = inject(EmployeeService);
  private readonly holidayService = inject(HolidayService);

  readonly employees = signal<Employee[]>([]);
  readonly shifts = signal<Shift[]>([]);
  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly exporting = signal(false);
  readonly importing = signal(false);
  readonly editingId = signal<number | null>(null);

  readonly errorMessage = signal<string | null>(null);
  readonly successMessage = signal<string | null>(null);
  readonly holidayPreview = signal<string | null>(null);
  readonly holidayServiceDown = signal(false);

  readonly selectedFile = signal<File | null>(null);
  readonly importResult = signal<ShiftImportResult | null>(null);

  readonly form = this.fb.nonNullable.group({
    employeeId: ['', Validators.required],
    date: ['', Validators.required],
    startTime: ['08:00', Validators.required],
    endTime: ['16:00', Validators.required]
  });

  readonly filterForm = this.fb.nonNullable.group({
    employeeId: [''],
    from: [''],
    to: ['']
  });

  ngOnInit(): void {
    this.loadEmployees();
    this.loadShifts();

    this.form.controls.employeeId.valueChanges.subscribe(() => this.checkSelectedDateHoliday());
    this.form.controls.date.valueChanges.subscribe(() => this.checkSelectedDateHoliday());
  }

  loadEmployees(): void {
    this.employeeService.getAll().subscribe({
      next: (data) => this.employees.set(data),
      error: (err) => this.errorMessage.set(extractApiErrorMessage(err))
    });
  }

  loadShifts(): void {
    this.loading.set(true);
    this.errorMessage.set(null);

    const raw = this.filterForm.getRawValue();
    this.shiftService
      .getAll({
        employeeId: raw.employeeId ? Number(raw.employeeId) : null,
        from: raw.from || null,
        to: raw.to || null
      })
      .subscribe({
        next: (data) => {
          this.shifts.set(data);
          this.loading.set(false);
        },
        error: (err) => {
          this.errorMessage.set(extractApiErrorMessage(err));
          this.loading.set(false);
        }
      });
  }

  applyFilters(): void {
    this.loadShifts();
  }

  clearFilters(): void {
    this.filterForm.reset({ employeeId: '', from: '', to: '' });
    this.loadShifts();
  }

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const raw = this.form.getRawValue();
    const payload = {
      employeeId: Number(raw.employeeId),
      date: raw.date,
      startTime: this.toApiTime(raw.startTime),
      endTime: this.toApiTime(raw.endTime)
    };

    this.saving.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    const currentId = this.editingId();
    const request$ = currentId
      ? this.shiftService.update(currentId, payload)
      : this.shiftService.create(payload);

    request$.subscribe({
      next: () => {
        this.saving.set(false);
        this.successMessage.set(
          currentId
            ? 'Turno actualizado correctamente.'
            : 'Turno creado correctamente.'
        );
        this.resetForm();
        this.loadShifts();
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(extractApiErrorMessage(err));
      }
    });
  }

  startEdit(shift: Shift): void {
    this.editingId.set(shift.id);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    this.form.setValue({
      employeeId: String(shift.employeeId),
      date: shift.date,
      startTime: this.formatTime(shift.startTime),
      endTime: this.formatTime(shift.endTime)
    });
  }

  cancelEdit(): void {
    this.resetForm();
  }

  deleteShift(shift: Shift): void {
    const confirmed = window.confirm(
      `¿Eliminar el turno de "${shift.employeeName}" del ${shift.date} (${this.formatTime(shift.startTime)} - ${this.formatTime(shift.endTime)})?`
    );
    if (!confirmed) {
      return;
    }

    this.errorMessage.set(null);
    this.successMessage.set(null);

    this.shiftService.delete(shift.id).subscribe({
      next: () => {
        if (this.editingId() === shift.id) {
          this.resetForm();
        }
        this.successMessage.set('Turno eliminado correctamente.');
        this.loadShifts();
      },
      error: (err) => {
        this.errorMessage.set(extractApiErrorMessage(err));
      }
    });
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files && input.files.length > 0 ? input.files[0] : null;
    this.selectedFile.set(file);
  }

  importExcel(fileInput: HTMLInputElement): void {
    const file = this.selectedFile();
    if (!file) {
      return;
    }

    this.importing.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);
    this.importResult.set(null);

    this.shiftService.importExcel(file).subscribe({
      next: (result) => {
        this.importing.set(false);
        this.importResult.set(result);
        this.selectedFile.set(null);
        fileInput.value = '';

        if (result.importedCount > 0) {
          this.loadShifts();
        }
      },
      error: (err) => {
        this.importing.set(false);
        this.errorMessage.set(extractApiErrorMessage(err));
      }
    });
  }

  exportExcel(): void {
    const raw = this.filterForm.getRawValue();
    this.exporting.set(true);
    this.errorMessage.set(null);

    this.shiftService.exportExcel(raw.from || null, raw.to || null).subscribe({
      next: (response) => {
        this.exporting.set(false);
        const blob = response.body;
        if (!blob) {
          return;
        }

        const fileName = this.extractFileName(response.headers.get('Content-Disposition')) ?? 'turnos.xlsx';
        const url = window.URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = fileName;
        anchor.click();
        window.URL.revokeObjectURL(url);
      },
      error: (err) => {
        this.exporting.set(false);
        this.errorMessage.set(extractApiErrorMessage(err));
      }
    });
  }

  isOvernight(shift: Shift): boolean {
    return shift.endTime < shift.startTime;
  }

  formatTime(value: string): string {
    return value ? value.slice(0, 5) : '';
  }

  private checkSelectedDateHoliday(): void {
    const employeeId = Number(this.form.controls.employeeId.value);
    const date = this.form.controls.date.value;

    if (!employeeId || !date || date.length < 10) {
      this.holidayPreview.set(null);
      this.holidayServiceDown.set(false);
      return;
    }

    const employee = this.employees().find((e) => e.id === employeeId);
    const year = Number(date.slice(0, 4));
    if (!employee || Number.isNaN(year)) {
      this.holidayPreview.set(null);
      return;
    }

    this.holidayService.getPublicHolidays(employee.countryCode, year).subscribe({
      next: (result) => {
        if (!result.isAvailable) {
          this.holidayServiceDown.set(true);
          this.holidayPreview.set(null);
          return;
        }

        this.holidayServiceDown.set(false);
        const matches = result.holidays
          .filter((h) => h.date === date)
          .map((h) => h.localName);

        const uniqueNames = Array.from(new Set(matches));
        this.holidayPreview.set(
          uniqueNames.length > 0
            ? `Feriado en ${employee.countryCode}: ${uniqueNames.join(' / ')}`
            : null
        );
      },
      error: () => {
        this.holidayServiceDown.set(true);
        this.holidayPreview.set(null);
      }
    });
  }

  private resetForm(): void {
    this.editingId.set(null);
    this.holidayPreview.set(null);
    this.holidayServiceDown.set(false);
    this.form.reset({
      employeeId: '',
      date: '',
      startTime: '08:00',
      endTime: '16:00'
    });
  }

  private toApiTime(value: string): string {
    return value.length === 5 ? `${value}:00` : value;
  }

  private extractFileName(contentDisposition: string | null): string | null {
    if (!contentDisposition) {
      return null;
    }

    const utf8Match = /filename\*=UTF-8''([^;\n]+)/i.exec(contentDisposition);
    if (utf8Match?.[1]) {
      return decodeURIComponent(utf8Match[1].replace(/['"]/g, ''));
    }

    const basicMatch = /filename=([^;\n]+)/i.exec(contentDisposition);
    return basicMatch?.[1] ? basicMatch[1].replace(/['"]/g, '').trim() : null;
  }
}