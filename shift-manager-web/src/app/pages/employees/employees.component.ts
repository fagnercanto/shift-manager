import { Component, OnInit, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Employee } from '../../models/shift-manager.models';
import { EmployeeService } from '../../services/employee.service';
import { extractApiErrorMessage } from '../../utils/http-error.util';

@Component({
  selector: 'app-employees',
  standalone: true,
  imports: [ReactiveFormsModule],
  templateUrl: './employees.component.html'
})
export class EmployeesComponent implements OnInit {
  private readonly fb = inject(FormBuilder);
  private readonly employeeService = inject(EmployeeService);

  readonly employees = signal<Employee[]>([]);
  readonly loading = signal(false);
  readonly saving = signal(false);
  readonly editingId = signal<number | null>(null);
  readonly errorMessage = signal<string | null>(null);
  readonly successMessage = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(120)]],
    email: ['', [Validators.required, Validators.email, Validators.maxLength(150)]],
    countryCode: ['ES', [Validators.required, Validators.pattern(/^[A-Za-z]{2}$/)]]
  });

  ngOnInit(): void {
    this.loadEmployees();
  }

  loadEmployees(): void {
    this.loading.set(true);
    this.errorMessage.set(null);

    this.employeeService.getAll().subscribe({
      next: (data) => {
        this.employees.set(data);
        this.loading.set(false);
      },
      error: (err) => {
        this.errorMessage.set(extractApiErrorMessage(err));
        this.loading.set(false);
      }
    });
  }

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    const raw = this.form.getRawValue();
    const payload = {
      name: raw.name.trim(),
      email: raw.email.trim(),
      countryCode: raw.countryCode.trim().toUpperCase()
    };

    this.saving.set(true);
    this.errorMessage.set(null);
    this.successMessage.set(null);

    const currentId = this.editingId();
    const request$ = currentId
      ? this.employeeService.update(currentId, payload)
      : this.employeeService.create(payload);

    request$.subscribe({
      next: () => {
        this.saving.set(false);
        this.successMessage.set(
          currentId
            ? 'Colaborador actualizado correctamente.'
            : 'Colaborador creado correctamente.'
        );
        this.resetForm();
        this.loadEmployees();
      },
      error: (err) => {
        this.saving.set(false);
        this.errorMessage.set(extractApiErrorMessage(err));
      }
    });
  }

  startEdit(employee: Employee): void {
    this.editingId.set(employee.id);
    this.errorMessage.set(null);
    this.successMessage.set(null);
    this.form.setValue({
      name: employee.name,
      email: employee.email,
      countryCode: employee.countryCode
    });
  }

  cancelEdit(): void {
    this.resetForm();
  }

  deleteEmployee(employee: Employee): void {
    const confirmed = window.confirm(
      `¿Eliminar al colaborador "${employee.name}"? También se eliminarán sus turnos asociados.`
    );
    if (!confirmed) {
      return;
    }

    this.errorMessage.set(null);
    this.successMessage.set(null);

    this.employeeService.delete(employee.id).subscribe({
      next: () => {
        if (this.editingId() === employee.id) {
          this.resetForm();
        }
        this.successMessage.set('Colaborador eliminado correctamente.');
        this.loadEmployees();
      },
      error: (err) => {
        this.errorMessage.set(extractApiErrorMessage(err));
      }
    });
  }

  private resetForm(): void {
    this.editingId.set(null);
    this.form.reset({
      name: '',
      email: '',
      countryCode: 'ES'
    });
  }
}