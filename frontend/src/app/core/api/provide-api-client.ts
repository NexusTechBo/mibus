import { EnvironmentProviders, inject, makeEnvironmentProviders } from '@angular/core';
import { ApiConfiguration } from '../../api/api-configuration';
import { API_BASE_URL } from '../config/api-base-url';

export function provideApiClient(): EnvironmentProviders {
  return makeEnvironmentProviders([
    {
      provide: ApiConfiguration,
      useFactory: () => {
        const configuration = new ApiConfiguration();
        configuration.rootUrl = inject(API_BASE_URL);
        return configuration;
      },
    },
  ]);
}
