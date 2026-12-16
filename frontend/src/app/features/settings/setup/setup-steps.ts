import { Direction } from '../../../api/models/direction';
import { FareTableState } from '../../../api/models/fare-table-state';

export interface SetupLine {
  id: string;
  code: string;
}

export interface SetupData {
  activeLines: readonly SetupLine[];
  publishedRoutes: readonly { lineId: string; direction: Direction }[];
  fareTables: readonly { lineId: string; state: FareTableState }[];
  ownerCount: number;
  activeBusCount: number;
  activeDriverCount: number;
  userCount: number;
}

export type SetupStepId =
  'mfa' | 'line' | 'routes' | 'fares' | 'owners' | 'buses' | 'drivers' | 'users';

export interface SetupStep {
  id: SetupStepId;
  title: string;
  description: string;
  done: boolean;
  optional: boolean;
  link: string;
  linkLabel: string;
  pending: string[];
}

const NO_LINE_YET = 'Primero registre una línea activa.';

function plural(count: number, one: string, many: string): string {
  return count === 1 ? `1 ${one}` : `${count} ${many}`;
}

function missingRoutes(data: SetupData): string[] {
  const published = new Set(
    data.publishedRoutes.map((route) => `${route.lineId}:${route.direction}`),
  );
  const pending: string[] = [];
  for (const line of data.activeLines) {
    const outbound = published.has(`${line.id}:Outbound`);
    const inbound = published.has(`${line.id}:Inbound`);
    if (!outbound && !inbound) {
      pending.push(`Línea ${line.code}: falta publicar la ida y la vuelta.`);
    } else if (!outbound) {
      pending.push(`Línea ${line.code}: falta publicar la ida.`);
    } else if (!inbound) {
      pending.push(`Línea ${line.code}: falta publicar la vuelta.`);
    }
  }
  return pending;
}

function missingFares(data: SetupData): string[] {
  const priced = new Set(
    data.fareTables
      .filter((table) => table.state === 'Current' || table.state === 'Scheduled')
      .map((table) => table.lineId),
  );
  return data.activeLines
    .filter((line) => !priced.has(line.id))
    .map((line) => `Línea ${line.code}: sin tarifa vigente ni programada.`);
}

export function setupSteps(data: SetupData): SetupStep[] {
  const hasLine = data.activeLines.length > 0;
  const routesPending = missingRoutes(data);
  const faresPending = missingFares(data);
  return [
    {
      id: 'mfa',
      title: 'Verificación en dos pasos',
      description: 'Su cuenta ya está protegida con la verificación en dos pasos.',
      done: true,
      optional: false,
      link: '/cuenta',
      linkLabel: 'Ir a Mi cuenta',
      pending: [],
    },
    {
      id: 'line',
      title: 'Registrar una línea',
      description: hasLine
        ? `La central tiene ${plural(data.activeLines.length, 'línea activa', 'líneas activas')}.`
        : 'Registre al menos una línea con su código, nombre y color.',
      done: hasLine,
      optional: false,
      link: '/configuracion/lineas',
      linkLabel: 'Ir a Líneas',
      pending: [],
    },
    {
      id: 'routes',
      title: 'Publicar las rutas de ida y de vuelta',
      description: !hasLine
        ? NO_LINE_YET
        : routesPending.length === 0
          ? 'Cada línea activa tiene publicada su ruta de ida y de vuelta.'
          : 'Cada línea activa necesita una ruta publicada en cada sentido para abrir turnos.',
      done: hasLine && routesPending.length === 0,
      optional: false,
      link: '/rutas',
      linkLabel: 'Ir a Rutas y zonas',
      pending: routesPending,
    },
    {
      id: 'fares',
      title: 'Cargar las tarifas',
      description: !hasLine
        ? NO_LINE_YET
        : faresPending.length === 0
          ? 'Cada línea activa tiene una tarifa vigente o programada.'
          : 'Cada línea activa necesita una tarifa vigente o programada para que el pasajero la consulte.',
      done: hasLine && faresPending.length === 0,
      optional: false,
      link: '/tarifas',
      linkLabel: 'Ir a Tarifas',
      pending: faresPending,
    },
    {
      id: 'owners',
      title: 'Registrar propietarios',
      description:
        data.ownerCount > 0
          ? `Hay ${plural(data.ownerCount, 'propietario registrado', 'propietarios registrados')}.`
          : 'Opcional: registre a los dueños de los buses para asignárselos.',
      done: data.ownerCount > 0,
      optional: true,
      link: '/flota/propietarios',
      linkLabel: 'Ir a Propietarios',
      pending: [],
    },
    {
      id: 'buses',
      title: 'Registrar buses',
      description:
        data.activeBusCount > 0
          ? `Hay ${plural(data.activeBusCount, 'bus activo', 'buses activos')}.`
          : 'Registre al menos un bus activo en una línea.',
      done: data.activeBusCount > 0,
      optional: false,
      link: '/flota/buses',
      linkLabel: 'Ir a Buses',
      pending: [],
    },
    {
      id: 'drivers',
      title: 'Registrar choferes',
      description:
        data.activeDriverCount > 0
          ? `Hay ${plural(data.activeDriverCount, 'chofer activo', 'choferes activos')}.`
          : 'Registre al menos un chofer: recibirá un PIN para entrar a la app.',
      done: data.activeDriverCount > 0,
      optional: false,
      link: '/flota/choferes',
      linkLabel: 'Ir a Choferes',
      pending: [],
    },
    {
      id: 'users',
      title: 'Invitar a otros usuarios',
      description:
        data.userCount > 1
          ? `El panel tiene ${plural(data.userCount, 'usuario', 'usuarios')}.`
          : 'Opcional: agregue otro administrador u operadores para el monitoreo.',
      done: data.userCount > 1,
      optional: true,
      link: '/configuracion/usuarios',
      linkLabel: 'Ir a Usuarios',
      pending: [],
    },
  ];
}

export function setupProgress(steps: readonly SetupStep[]): { done: number; total: number } {
  const required = steps.filter((step) => !step.optional);
  return { done: required.filter((step) => step.done).length, total: required.length };
}
