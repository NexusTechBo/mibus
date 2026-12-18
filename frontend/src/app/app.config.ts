import { ApplicationConfig, LOCALE_ID, provideBrowserGlobalErrorListeners } from '@angular/core';
import { registerLocaleData } from '@angular/common';
import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import localeEsBo from '@angular/common/locales/es-BO';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { routes } from './app.routes';
import { apiCredentialsInterceptor } from './core/api/api-credentials.interceptor';
import { conditionalRequestInterceptor } from './core/api/conditional-request';
import { provideApiClient } from './core/api/provide-api-client';
import { sessionRefreshInterceptor } from './core/auth/session-refresh.interceptor';

registerLocaleData(localeEsBo, 'es-BO');

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    { provide: LOCALE_ID, useValue: 'es-BO' },
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(
      withFetch(),
      withInterceptors([
        apiCredentialsInterceptor,
        conditionalRequestInterceptor,
        sessionRefreshInterceptor,
      ]),
    ),
    provideApiClient(),
  ],
};
