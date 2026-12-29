import {
  HttpClient,
  HttpContext,
  HttpErrorResponse,
  provideHttpClient,
  withInterceptors,
} from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import Keycloak from 'keycloak-js';
import { extractErrorMessage } from '../models/problem-details';
import { NotificationService } from '../services/notification.service';
import { SILENT_ERRORS, errorInterceptor } from './error.interceptor';

describe('errorInterceptor', () => {
  const keycloak = { login: vi.fn() };

  beforeEach(() => {
    vi.clearAllMocks();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([errorInterceptor])),
        provideHttpClientTesting(),
        { provide: Keycloak, useValue: keycloak },
      ],
    });
  });

  function fail(status: number, body: object = {}, silent = false): HttpErrorResponse {
    const failed = vi.fn();
    TestBed.inject(HttpClient)
      .get('/api/x', { context: new HttpContext().set(SILENT_ERRORS, silent) })
      .subscribe({ error: failed });
    const request = TestBed.inject(HttpTestingController).expectOne('/api/x');

    if (status === 0) {
      request.error(new ProgressEvent('error'));
    } else {
      request.flush(body, { status, statusText: 'Error' });
    }

    expect(failed).toHaveBeenCalledOnce();
    return failed.mock.calls[0][0];
  }

  const toasts = () => TestBed.inject(NotificationService).notifications();

  it.each([
    { status: 0, message: 'Could not reach the server. Check your connection and try again.' },
    { status: 403, message: "You don't have permission to do that." },
    { status: 500, message: 'Something went wrong. Please try again.' },
  ])('leaves $status to the component, without a toast', ({ status, message }) => {
    const error = fail(status);

    expect(extractErrorMessage(error)).toBe(message);
    expect(toasts()).toEqual([]);
    expect(keycloak.login).not.toHaveBeenCalled();
  });

  it('prefers the explanation of the server', () => {
    expect(extractErrorMessage(fail(403, { detail: 'Not your order.' }))).toBe('Not your order.');
  });

  it('asks to sign in again when the session expired', () => {
    fail(401);

    expect(toasts()).toHaveLength(1);
    expect(keycloak.login).toHaveBeenCalledOnce();
  });

  it('does nothing about an expired session in a silent request', () => {
    fail(401, {}, true);

    expect(toasts()).toEqual([]);
    expect(keycloak.login).not.toHaveBeenCalled();
  });
});
