import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import Keycloak from 'keycloak-js';
import { catchError, throwError } from 'rxjs';
import { NotificationService } from '../services/notification.service';

/**
 * Global error handling for every API call. JWT attachment + proactive
 * refresh is handled separately by keycloak-angular's
 * includeBearerTokenInterceptor (see app.config.ts) — by the time a request
 * gets here, the token was already fresh when it left, so a 401 means the
 * session is genuinely no longer valid, not "about to expire."
 *
 * Deliberately narrow: only an expired session is handled here. Every other
 * error is left to propagate so the calling component can show it inline
 * (extractErrorMessage) next to the field/action it belongs to —
 * toasting it too would double up with that inline message.
 */
export const SILENT_ERRORS = new HttpContextToken<boolean>(() => false);

export const errorInterceptor: HttpInterceptorFn = (req, next) => {
  const notifications = inject(NotificationService);
  const keycloak = inject(Keycloak);

  return next(req).pipe(
    catchError((error: unknown) => {
      const isExpired = error instanceof HttpErrorResponse && error.status === 401;

      if (isExpired && !req.context.get(SILENT_ERRORS)) {
        notifications.error('Your session has expired. Please sign in again.');
        void keycloak.login({ redirectUri: window.location.href });
      }
      return throwError(() => error);
    }),
  );
};
