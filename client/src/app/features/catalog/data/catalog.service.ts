import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { PagedResult } from '../../../core/models/paged-result';
import {
  ChangeProductRequest,
  CreateProductRequest,
  ProductDetails,
  ProductListItem,
} from './catalog.models';

@Injectable({ providedIn: 'root' })
export class CatalogService {
  private readonly http = inject(HttpClient);
  private readonly baseUrl = `${environment.apiBaseUrl}/products`;

  list(page: number, pageSize: number, search: string): Observable<PagedResult<ProductListItem>> {
    return this.http.get<PagedResult<ProductListItem>>(this.baseUrl, {
      params: { page, pageSize, search },
    });
  }

  get(sku: string): Observable<ProductDetails> {
    return this.http.get<ProductDetails>(`${this.baseUrl}/${encodeURIComponent(sku)}`);
  }

  createProduct(request: CreateProductRequest): Observable<unknown> {
    return this.http.post(this.baseUrl, request);
  }

  updateProduct(sku: string, request: ChangeProductRequest): Observable<unknown> {
    return this.http.put(`${this.baseUrl}/${encodeURIComponent(sku)}`, request);
  }

  uploadImage(sku: string, file: File): Observable<unknown> {
    return this.http.put(`${this.baseUrl}/${encodeURIComponent(sku)}/image`, file);
  }

  imageSource(imageUrl: string): string {
    return environment.apiBaseUrl.replace(/\/api$/, '') + imageUrl;
  }
}
