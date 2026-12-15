import { Route } from '@angular/router';
import { routes } from './app.routes';
import { NAV_SECTIONS } from './core/layout/navigation';

describe('routes', () => {
  const shell = routes.find((route) => route.path === '' && route.children) as Route;

  it('ya no tiene la herramienta de desarrollo /dev/tracking', () => {
    expect(routes.some((route) => route.path === 'dev/tracking')).toBe(false);
  });

  it('protege el layout y carga cada sección de forma diferida con su guard de rol', () => {
    expect(shell.canMatch).toHaveLength(1);
    for (const section of NAV_SECTIONS) {
      const route = shell.children?.find((child) => child.path === section.path);
      expect(route?.loadChildren, section.path).toBeDefined();
      expect(route?.canMatch, section.path).toHaveLength(1);
    }
  });

  it('tiene login, 403 y 404', () => {
    expect(routes.find((route) => route.path === 'login')?.canMatch).toHaveLength(1);
    expect(routes.some((route) => route.path === '403')).toBe(true);
    expect(routes.at(-1)?.path).toBe('**');
  });
});
