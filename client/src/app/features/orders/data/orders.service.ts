import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../core/models/paged-result';
import { OrderDetails, OrderListItem, OrderState } from './orders.models';

@Injectable({ providedIn: 'root' })
export class OrdersService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/orders`;

  list(
    page: number,
    pageSize: number,
    search: string,
    state: OrderState | null,
    customerId: string | null,
  ): Observable<PagedResult<OrderListItem>> {
    return this.http.get<PagedResult<OrderListItem>>(this.baseUrl, {
      params: {
        page,
        pageSize,
        search,
        ...(state && { state }),
        ...(customerId && { customerId }),
      },
    });
  }

  get(id: string): Observable<OrderDetails> {
    return this.http.get<OrderDetails>(`${this.baseUrl}/${id}`);
  }

  ship(id: string): Observable<unknown> {
    return this.http.post(`${this.baseUrl}/${id}/ship`, null);
  }

  cancel(id: string): Observable<unknown> {
    return this.http.post(`${this.baseUrl}/${id}/cancel`, null);
  }
}
