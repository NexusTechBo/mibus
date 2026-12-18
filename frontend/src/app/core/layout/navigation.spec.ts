import { sectionRoles, sectionsFor } from './navigation';

describe('menú según rol', () => {
  const paths = (role: Parameters<typeof sectionsFor>[0]) => sectionsFor(role).map((s) => s.path);

  it('el TenantAdmin ve todas las secciones de la central', () => {
    expect(paths('TenantAdmin')).toEqual([
      'monitoreo',
      'alertas',
      'flota',
      'turnos',
      'rutas',
      'tarifas',
      'reportes',
      'configuracion',
    ]);
  });

  it('el operador no ve rutas ni configuración, pero sí reportes', () => {
    expect(paths('TenantOperator')).toEqual([
      'monitoreo',
      'alertas',
      'flota',
      'turnos',
      'tarifas',
      'reportes',
    ]);
  });

  it('el PlatformAdmin solo ve centrales', () => {
    expect(paths('PlatformAdmin')).toEqual(['plataforma']);
    expect(paths(null)).toEqual([]);
  });

  it('falla con una sección desconocida', () => {
    expect(() => sectionRoles('inexistente')).toThrow();
  });
});
