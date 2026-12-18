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
      'configuracion',
    ]);
  });

  it('el operador no ve rutas ni configuración', () => {
    expect(paths('TenantOperator')).toEqual(['monitoreo', 'alertas', 'flota', 'turnos', 'tarifas']);
  });

  it('el PlatformAdmin solo ve centrales', () => {
    expect(paths('PlatformAdmin')).toEqual(['plataforma']);
    expect(paths(null)).toEqual([]);
  });

  it('falla con una sección desconocida', () => {
    expect(() => sectionRoles('reportes')).toThrow();
  });
});
