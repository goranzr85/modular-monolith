import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, of, tap } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { CartItem } from '../../../core/cart/cart.service';
import { PendingOrderService } from '../../../core/cart/pending-order.service';
import { SILENT_ERRORS } from '../../../core/interceptors/error.interceptor';
import { PagedResult } from '../../../core/models/paged-result';
import { ProblemDetails } from '../../../core/models/problem-details';
import { Address } from '../../customers/data/customers.models';
import { OrderDetails, OrderListItem } from '../../orders/data/orders.models';

export interface PlaceOrderRequest {
  orderId: string;
  items: CartItem[];
  recipient: string;
  shippingAddress: Address;
}

export interface PlaceOrderProblem extends ProblemDetails {
  prices?: { sku: string; price: number }[];
  unknownSkus?: string[];
}

@Injectable({ providedIn: 'root' })
export class MyOrdersService {
  private readonly http = inject(HttpClient);
  private readonly pendingOrder = inject(PendingOrderService);
  private readonly url = `${environment.apiBaseUrl}/my/orders`;

  list(page: number, pageSize: number): Observable<PagedResult<OrderListItem>> {
    return this.http.get<PagedResult<OrderListItem>>(this.url, { params: { page, pageSize } });
  }

  get(id: string, silent = false): Observable<OrderDetails> {
    return this.http
      .get<OrderDetails>(`${this.url}/${id}`, {
        context: new HttpContext().set(SILENT_ERRORS, silent),
      })
      .pipe(tap((order) => this.pendingOrder.settle(order)));
  }

  place(request: PlaceOrderRequest): Observable<OrderDetails> {
    return this.http.post<OrderDetails>(this.url, request);
  }

  cancel(id: string): Observable<unknown> {
    return this.http.post(`${this.url}/${id}/cancel`, null);
  }

  settlePending(): Observable<OrderDetails | null> {
    const id = this.pendingOrder.id;

    return id === null ? of(null) : this.get(id, true).pipe(catchError(() => of(null)));
  }
}
