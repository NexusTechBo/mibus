import { inject } from '@angular/core';
import { CanMatchFn, Router, UrlSegment, UrlTree } from '@angular/router';
import { UserRole } from '../../api/models/user-role';
import { homePathFor } from './roles';
import { SessionStore, SessionUnavailableError, SessionUser } from './session.store';

export const OFFLINE_PATH = '/sin-conexion';

export function safeReturnUrl(value: unknown): string | null {
  if (typeof value !== 'string' || !value.startsWith('/') || value.startsWith('//')) {
    return null;
  }
  if (value.startsWith('/login') || value.startsWith(OFFLINE_PATH)) {
    return null;
  }
  return value;
}

function attemptedUrl(router: Router, segments: UrlSegment[]): string {
  const navigation = router.currentNavigation();
  const target = navigation?.finalUrl ?? navigation?.extractedUrl;
  if (target) {
    return router.serializeUrl(target);
  }
  return `/${segments.map((segment) => segment.path).join('/')}`;
}

function redirectTree(router: Router, path: string, segments: UrlSegment[]): UrlTree {
  const returnUrl = safeReturnUrl(attemptedUrl(router, segments));
  return router.createUrlTree([path], {
    queryParams: returnUrl && returnUrl !== '/' ? { returnUrl } : {},
  });
}

type Resolution = SessionUser | null | 'unavailable';

async function resolveSession(session: SessionStore): Promise<Resolution> {
  try {
    return await session.ensureLoaded();
  } catch (error) {
    if (error instanceof SessionUnavailableError) {
      return 'unavailable';
    }
    throw error;
  }
}

function guardFor(onUser: (user: SessionUser, router: Router) => true | UrlTree): CanMatchFn {
  return async (_route, segments) => {
    const router = inject(Router);
    const resolution = await resolveSession(inject(SessionStore));
    if (resolution === 'unavailable') {
      return redirectTree(router, OFFLINE_PATH, segments);
    }
    if (resolution === null) {
      return redirectTree(router, '/login', segments);
    }
    return onUser(resolution, router);
  };
}

export const authenticatedGuard: CanMatchFn = guardFor(() => true);

export const homeRedirectGuard: CanMatchFn = guardFor((user, router) =>
  router.parseUrl(homePathFor(user.role)),
);

export function roleGuard(roles: readonly UserRole[]): CanMatchFn {
  return guardFor((user, router) => (roles.includes(user.role) ? true : router.parseUrl('/403')));
}

export const guestGuard: CanMatchFn = async () => {
  const router = inject(Router);
  const resolution = await resolveSession(inject(SessionStore));
  return resolution && resolution !== 'unavailable'
    ? router.parseUrl(homePathFor(resolution.role))
    : true;
};
