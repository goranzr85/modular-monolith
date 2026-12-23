import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { SILENT_ERRORS } from '../../../core/interceptors/error.interceptor';

export type StockLabel = 'InStock' | 'FewLeft' | 'OutOfStock';

export type StockLabels = ReadonlyMap<string, StockLabel>;

@Injectable({ providedIn: 'root' })
export class AvailabilityService {
  private readonly http = inject(HttpClient);

  labels(skus: string[]): Observable<StockLabels> {
    if (skus.length === 0) {
      return of(new Map<string, StockLabel>());
    }

    return this.http
      .get<{ sku: string; label: StockLabel }[]>(`${environment.apiBaseUrl}/availability`, {
        params: new HttpParams({ fromObject: { sku: skus } }),
        context: new HttpContext().set(SILENT_ERRORS, true),
      })
      .pipe(
        map((items) => new Map(items.map((item) => [item.sku, item.label]))),
        catchError(() => of(new Map<string, StockLabel>())),
      );
  }
}
