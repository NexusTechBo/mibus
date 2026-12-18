import { HttpContextToken, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';

export const IF_NONE_MATCH = new HttpContextToken<string | null>(() => null);

export const conditionalRequestInterceptor: HttpInterceptorFn = (request, next) => {
  const etag = request.context.get(IF_NONE_MATCH);
  return next(etag ? request.clone({ setHeaders: { 'If-None-Match': etag } }) : request);
};

export function isNotModified(error: unknown): boolean {
  return error instanceof HttpErrorResponse && error.status === 304;
}
