import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../core/models/paged-result';
import { AdjustStockRequest, ReceiveStockRequest, ShipStockRequest, StockItem } from './warehouse.models';

@Injectable({ providedIn: 'root' })
export class WarehouseService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/stock`;
  private readonly shippingUrl = `${environment.apiBaseUrl}/warehouse/shipping`;

  list(page: number, pageSize: number, search: string): Observable<PagedResult<StockItem>> {
    return this.http.get<PagedResult<StockItem>>(this.baseUrl, { params: { page, pageSize, search } });
  }

  receive(sku: string, request: ReceiveStockRequest): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${encodeURIComponent(sku)}/receive`, request);
  }

  ship(sku: string, request: ShipStockRequest): Observable<void> {
    return this.http.post<void>(`${this.shippingUrl}/${encodeURIComponent(sku)}`, request);
  }

  increase(sku: string, request: AdjustStockRequest): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${encodeURIComponent(sku)}/increase`, request);
  }

  decrease(sku: string, request: AdjustStockRequest): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${encodeURIComponent(sku)}/decrease`, request);
  }
}
