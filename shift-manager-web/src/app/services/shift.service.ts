import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams, HttpResponse } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import {
  CreateShiftRequest,
  Shift,
  ShiftImportResult,
  UpdateShiftRequest
} from '../models/shift-manager.models';

export interface ShiftFilters {
  employeeId?: number | null;
  from?: string | null;
  to?: string | null;
}

@Injectable({ providedIn: 'root' })
export class ShiftService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/Shifts`;

  getAll(filters?: ShiftFilters): Observable<Shift[]> {
    let params = new HttpParams();

    if (filters?.employeeId) {
      params = params.set('employeeId', String(filters.employeeId));
    }
    if (filters?.from) {
      params = params.set('from', filters.from);
    }
    if (filters?.to) {
      params = params.set('to', filters.to);
    }

    return this.http.get<Shift[]>(this.baseUrl, { params });
  }

  create(payload: CreateShiftRequest): Observable<Shift> {
    return this.http.post<Shift>(this.baseUrl, payload);
  }

  update(id: number, payload: UpdateShiftRequest): Observable<Shift> {
    return this.http.put<Shift>(`${this.baseUrl}/${id}`, payload);
  }

  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  importExcel(file: File): Observable<ShiftImportResult> {
    const formData = new FormData();
    formData.append('file', file);
    return this.http.post<ShiftImportResult>(`${this.baseUrl}/import`, formData);
  }

  exportExcel(from?: string | null, to?: string | null): Observable<HttpResponse<Blob>> {
    let params = new HttpParams();
    if (from) {
      params = params.set('from', from);
    }
    if (to) {
      params = params.set('to', to);
    }

    return this.http.get(`${this.baseUrl}/export`, {
      params,
      observe: 'response',
      responseType: 'blob'
    });
  }
}