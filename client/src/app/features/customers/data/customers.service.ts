import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../core/models/paged-result';
import { CustomerDetails, CustomerListItem } from './customers.models';

@Injectable({ providedIn: 'root' })
export class CustomersService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/customers`;

  list(page: number, pageSize: number, search: string): Observable<PagedResult<CustomerListItem>> {
    return this.http.get<PagedResult<CustomerListItem>>(this.baseUrl, {
      params: { page, pageSize, search },
    });
  }

  get(id: string): Observable<CustomerDetails> {
    return this.http.get<CustomerDetails>(`${this.baseUrl}/${encodeURIComponent(id)}`);
  }
}
