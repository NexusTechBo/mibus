import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { API_BASE_URL } from '../config/api-base-url';

export function isApiUrl(url: string, apiBaseUrl: string): boolean {
  return apiBaseUrl === ''
    ? url.startsWith('/') && !url.startsWith('//')
    : url.startsWith(`${apiBaseUrl}/`);
}

export const apiCredentialsInterceptor: HttpInterceptorFn = (request, next) => {
  const isApiRequest = isApiUrl(request.url, inject(API_BASE_URL));
  return next(isApiRequest ? request.clone({ withCredentials: true }) : request);
};
