import { routes } from './app.routes';

describe('routes', () => {
  it('registra /dev/tracking fuera de producción', () => {
    expect(routes.some((route) => route.path === 'dev/tracking')).toBe(true);
  });
});
