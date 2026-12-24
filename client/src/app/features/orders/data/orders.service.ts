import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../core/models/paged-result';
import { OrderListItem, OrderState } from './orders.models';

@Injectable({ providedIn: 'root' })
export class OrdersService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/orders`;

  list(page: number, pageSize: number, search: string, state: OrderState | null): Observable<PagedResult<OrderListItem>> {
    return this.http.get<PagedResult<OrderListItem>>(this.baseUrl, {
      params: { page, pageSize, search, ...(state && { state }) },
    });
  }
}
