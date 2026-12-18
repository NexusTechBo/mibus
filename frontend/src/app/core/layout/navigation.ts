import { UserRole } from '../../api/models/user-role';
import { IconName } from '../../shared/ui/icon';
import { PLATFORM_ROLES, TENANT_ADMIN_ROLES, TENANT_STAFF_ROLES } from '../auth/roles';

export interface NavSection {
  path: string;
  label: string;
  icon: IconName;
  roles: readonly UserRole[];
}

export const NAV_SECTIONS: readonly NavSection[] = [
  { path: 'monitoreo', label: 'Monitoreo', icon: 'map', roles: TENANT_STAFF_ROLES },
  { path: 'alertas', label: 'Alertas', icon: 'alert', roles: TENANT_STAFF_ROLES },
  { path: 'flota', label: 'Flota', icon: 'bus', roles: TENANT_STAFF_ROLES },
  { path: 'turnos', label: 'Turnos', icon: 'clock', roles: TENANT_STAFF_ROLES },
  { path: 'rutas', label: 'Rutas y zonas', icon: 'route', roles: TENANT_ADMIN_ROLES },
  { path: 'tarifas', label: 'Tarifas', icon: 'ticket', roles: TENANT_STAFF_ROLES },
  { path: 'reportes', label: 'Reportes', icon: 'chart', roles: TENANT_STAFF_ROLES },
  { path: 'configuracion', label: 'Configuración', icon: 'settings', roles: TENANT_ADMIN_ROLES },
  { path: 'plataforma', label: 'Centrales', icon: 'building', roles: PLATFORM_ROLES },
];

export function sectionRoles(path: string): readonly UserRole[] {
  const section = NAV_SECTIONS.find((item) => item.path === path);
  if (!section) {
    throw new Error(`Sección desconocida: ${path}`);
  }
  return section.roles;
}

export function sectionsFor(role: UserRole | null): NavSection[] {
  return role ? NAV_SECTIONS.filter((section) => section.roles.includes(role)) : [];
}
