import { HttpContext, HttpContextToken } from '@angular/common/http';

export const SKIP_SESSION_REFRESH = new HttpContextToken<boolean>(() => false);

export function withoutSessionRefresh(context: HttpContext = new HttpContext()): HttpContext {
  return context.set(SKIP_SESSION_REFRESH, true);
}
