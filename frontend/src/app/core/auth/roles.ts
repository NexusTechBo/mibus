import { UserRole } from '../../api/models/user-role';

export const PLATFORM_ROLES: readonly UserRole[] = ['PlatformAdmin'];
export const TENANT_STAFF_ROLES: readonly UserRole[] = ['TenantAdmin', 'TenantOperator'];
export const TENANT_ADMIN_ROLES: readonly UserRole[] = ['TenantAdmin'];
export const PANEL_ROLES: readonly UserRole[] = [...PLATFORM_ROLES, ...TENANT_STAFF_ROLES];

export const ROLE_LABELS: Record<UserRole, string> = {
  PlatformAdmin: 'Administrador de plataforma',
  TenantAdmin: 'Administrador de la central',
  TenantOperator: 'Operador',
};

export function isTenantStaff(role: UserRole | null | undefined): boolean {
  return role !== null && role !== undefined && TENANT_STAFF_ROLES.includes(role);
}

export function homePathFor(role: UserRole): string {
  return role === 'PlatformAdmin' ? '/plataforma' : '/monitoreo';
}

export function canManageFleet(role: UserRole | null | undefined): boolean {
  return role === 'TenantAdmin';
}

export function canOperateShifts(role: UserRole | null | undefined): boolean {
  return isTenantStaff(role);
}
