import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { catchError, switchMap, throwError } from 'rxjs';
import { isProblem, readProblem } from '../../shared/forms/problem-details';
import { isApiUrl } from '../api/api-credentials.interceptor';
import { API_BASE_URL } from '../config/api-base-url';
import { SKIP_SESSION_REFRESH } from './session-context';
import { SessionStore } from './session.store';

const CREDENTIAL_PROBLEM_TYPES = new Set(['invalid-credentials']);

function needsRenewal(error: unknown): boolean {
  if (!(error instanceof HttpErrorResponse) || error.status !== 401) {
    return false;
  }
  const type = readProblem(error)?.type;
  return !type || !CREDENTIAL_PROBLEM_TYPES.has(type);
}

export const sessionRefreshInterceptor: HttpInterceptorFn = (request, next) => {
  if (request.context.get(SKIP_SESSION_REFRESH) || !isApiUrl(request.url, inject(API_BASE_URL))) {
    return next(request);
  }
  const session = inject(SessionStore);
  return next(request).pipe(
    catchError((error: unknown) => {
      if (!needsRenewal(error)) {
        return throwError(() => error);
      }
      return session.renew().pipe(
        catchError((refreshError: unknown) =>
          throwError(() => (isProblem(refreshError, 401) ? error : refreshError)),
        ),
        switchMap(() => next(request)),
      );
    }),
  );
};
