import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, of, throwError } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { Address } from '../../customers/data/customers.models';

/** The email is not part of it: the server takes it from the token. */
export interface SaveProfileRequest {
  firstName: string;
  middleName: string | null;
  lastName: string;
  phone: string | null;
  shippingAddress: Address;
}

export interface Profile extends SaveProfileRequest {
  email: string;
}

@Injectable({ providedIn: 'root' })
export class ProfileService {
  private readonly http = inject(HttpClient);
  private readonly url = `${environment.apiBaseUrl}/my/profile`;

  /** Null before the first save. */
  get(): Observable<Profile | null> {
    return this.http
      .get<Profile>(this.url)
      .pipe(
        catchError((error: unknown) =>
          error instanceof HttpErrorResponse && error.status === 404
            ? of(null)
            : throwError(() => error),
        ),
      );
  }

  save(request: SaveProfileRequest): Observable<unknown> {
    return this.http.put(this.url, request);
  }
}
