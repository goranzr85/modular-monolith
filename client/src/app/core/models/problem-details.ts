import { HttpErrorResponse } from '@angular/common/http';

/**
 * RFC 7807 shape returned by every error from every backend endpoint
 * (Modular.Common.ErrorOrExtensions.ToResult / the global exception handler).
 * Only ever one error per response — never a per-field map.
 */
export interface ProblemDetails {
  type?: string;
  title?: string | null;
  status?: number;
  detail?: string;
}

export const FALLBACK_ERROR_MESSAGE = 'Something went wrong. Please try again.';
export const UNREACHABLE_MESSAGE =
  'Could not reach the server. Check your connection and try again.';
export const FORBIDDEN_MESSAGE = "You don't have permission to do that.";

export function extractErrorMessage(error: unknown): string {
  if (
    error &&
    typeof error === 'object' &&
    'error' in error &&
    error.error &&
    typeof error.error === 'object' &&
    'detail' in error.error &&
    typeof (error.error as ProblemDetails).detail === 'string'
  ) {
    return (error.error as ProblemDetails).detail as string;
  }

  if (error instanceof HttpErrorResponse && error.status === 0) {
    return UNREACHABLE_MESSAGE;
  }

  if (error instanceof HttpErrorResponse && error.status === 403) {
    return FORBIDDEN_MESSAGE;
  }

  return FALLBACK_ERROR_MESSAGE;
}
