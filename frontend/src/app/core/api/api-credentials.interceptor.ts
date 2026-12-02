import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { API_BASE_URL } from '../config/api-base-url';

export const apiCredentialsInterceptor: HttpInterceptorFn = (request, next) => {
  const isApiRequest = request.url.startsWith(`${inject(API_BASE_URL)}/`);
  return next(isApiRequest ? request.clone({ withCredentials: true }) : request);
};
