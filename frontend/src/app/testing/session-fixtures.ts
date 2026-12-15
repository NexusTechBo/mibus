import { MeResponse } from '../api/models/me-response';

export const FIXTURE_NOW = new Date('2026-12-14T15:00:00Z');

export function me(overrides: Partial<MeResponse> = {}): MeResponse {
  return {
    id: 'u1',
    email: 'admin@central.bo',
    fullName: 'Ana Rojas',
    role: 'TenantAdmin',
    sessionExpiresAt: new Date(Date.now() + 15 * 60 * 1000).toISOString(),
    sessionExpiresInSeconds: 900,
    tenant: { id: 't1', name: 'Central de prueba', slug: 'central-prueba' },
    ...overrides,
  };
}
