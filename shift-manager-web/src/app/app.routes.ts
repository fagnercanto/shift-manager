import { Routes } from '@angular/router';
import { EmployeesComponent } from './pages/employees/employees.component';
import { ShiftsComponent } from './pages/shifts/shifts.component';

export const routes: Routes = [
  { path: 'shifts', component: ShiftsComponent },
  { path: 'employees', component: EmployeesComponent },
  { path: '', redirectTo: 'shifts', pathMatch: 'full' },
  { path: '**', redirectTo: 'shifts' }
];