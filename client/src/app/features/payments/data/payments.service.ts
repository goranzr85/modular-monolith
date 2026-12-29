import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, map, switchMap } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { SILENT_ERRORS } from '../../../core/interceptors/error.interceptor';
import { PagedResult } from '../../../core/models/paged-result';
import { PaymentDetails, PaymentListItem } from './payments.models';

const SILENT = { context: new HttpContext().set(SILENT_ERRORS, true) };

@Injectable({ providedIn: 'root' })
export class PaymentsService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/payments`;
  private readonly myUrl = `${environment.apiBaseUrl}/my/payments`;

  get(orderId: string): Observable<PaymentDetails> {
    return this.http.get<PaymentDetails>(`${this.url}/${orderId}`, SILENT);
  }

  failedRefunds(
    page: number,
    pageSize: number,
    silent = false,
  ): Observable<PagedResult<PaymentListItem>> {
    return this.http.get<PagedResult<PaymentListItem>>(this.url, {
      params: { page, pageSize, refundStatus: 'Failed' },
      context: new HttpContext().set(SILENT_ERRORS, silent),
    });
  }

  getMine(orderId: string): Observable<PaymentDetails> {
    return this.http.get<PaymentDetails>(`${this.myUrl}/${orderId}`, SILENT);
  }

  clientSecret(orderId: string): Observable<string> {
    return this.http
      .post<{ clientSecret: string }>(`${this.myUrl}/${orderId}/client-secret`, null)
      .pipe(map((response) => response.clientSecret));
  }

  payWithFakeGateway(orderId: string, succeeded: boolean): Observable<unknown> {
    return this.clientSecret(orderId).pipe(
      switchMap(() => this.http.post(`${this.myUrl}/${orderId}/fake-result`, { succeeded })),
    );
  }
}
