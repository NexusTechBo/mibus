import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Direction } from '../../../api/models/direction';
import { RoutesService } from '../../../api/services/routes.service';
import { isProblem, problemMessage } from '../../../shared/forms/problem-details';
import { DIRECTION_NAMES } from './route-labels';

export const ROUTES_PATH = '/rutas/recorridos';

export function draftExistsMessage(direction: Direction): string {
  return `Ya existe un borrador de la ${DIRECTION_NAMES[direction]} de esta línea, pero no se pudo abrir. Actualice la página para continuarlo.`;
}

export async function openExistingDraft(
  routes: RoutesService,
  router: Router,
  lineId: string,
  direction: Direction,
): Promise<string | null> {
  try {
    const result = await firstValueFrom(
      routes.listRoutes({ lineId, direction, status: 'Draft', page: 1, pageSize: 1 }),
    );
    const draft = result.items[0];
    if (!draft) {
      return draftExistsMessage(direction);
    }
    await router.navigate([ROUTES_PATH, draft.id]);
    return null;
  } catch (error) {
    return problemMessage(error);
  }
}

export async function createDraftFrom(
  routes: RoutesService,
  router: Router,
  source: { id: string; lineId: string; direction: Direction },
): Promise<string | null> {
  try {
    const draft = await firstValueFrom(routes.createRouteDraftFrom({ id: source.id }));
    await router.navigate([ROUTES_PATH, draft.id]);
    return null;
  } catch (error) {
    if (isProblem(error, 409, 'conflict')) {
      return openExistingDraft(routes, router, source.lineId, source.direction);
    }
    return problemMessage(error);
  }
}
