import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../environments/environment';
import { HolidayLookupResult } from '../models/shift-manager.models';

@Injectable({ providedIn: 'root' })
export class HolidayService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiUrl}/Holidays`;

  getPublicHolidays(countryCode: string, year: number): Observable<HolidayLookupResult> {
    const params = new HttpParams()
      .set('countryCode', countryCode)
      .set('year', String(year));

    return this.http.get<HolidayLookupResult>(this.baseUrl, { params });
  }
}