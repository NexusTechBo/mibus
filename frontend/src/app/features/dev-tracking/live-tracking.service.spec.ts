import { TestBed } from '@angular/core/testing';
import { HubConnection } from '@microsoft/signalr';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { HUB_CONNECTION_FACTORY, LiveTrackingService } from './live-tracking.service';
import { BusMoved, BusRemoved, Direction, LineBusMoved, POC_LINE_ID } from './tracking.models';

type Handler = (...args: never[]) => void;

class FakeHubConnection {
  readonly handlers = new Map<string, Handler>();
  readonly invocations: { method: string; args: unknown[] }[] = [];
  snapshots: Partial<Record<Direction, BusMoved[]>> = {};
  joinErrors: Partial<Record<Direction, Error>> = {};
  private reconnecting?: (error?: Error) => void;
  private reconnected?: (connectionId?: string) => void;

  start = vi.fn(async () => undefined);
  stop = vi.fn(async () => undefined);
  on(method: string, handler: Handler): void {
    this.handlers.set(method, handler);
  }
  onreconnecting(cb: (error?: Error) => void): void {
    this.reconnecting = cb;
  }
  onreconnected(cb: (connectionId?: string) => void): void {
    this.reconnected = cb;
  }
  onclose(): void {}
  async invoke(method: string, ...args: unknown[]): Promise<unknown> {
    this.invocations.push({ method, args });
    const joinError = method === 'JoinLine' ? this.joinErrors[args[1] as Direction] : undefined;
    if (joinError) throw joinError;
    return method === 'JoinLine' ? (this.snapshots[args[1] as Direction] ?? []) : undefined;
  }

  emit(method: string, payload: unknown): void {
    (this.handlers.get(method) as (p: unknown) => void)(payload);
  }
  simulateReconnecting(error = new Error('se cortó')): void {
    this.reconnecting?.(error);
  }
  simulateReconnect(): void {
    this.simulateReconnecting();
    this.reconnected?.('nuevo-id');
  }
  joinCalls(): unknown[][] {
    return this.invocations.filter((i) => i.method === 'JoinLine').map((i) => i.args);
  }
}

const ROUTES: Record<Direction, string> = { Outbound: 'ruta-ida', Inbound: 'ruta-vuelta' };

const bus = (busId: string, direction: Direction, recordedAt: string, lat = -17.39): BusMoved => ({
  busId,
  lineId: POC_LINE_ID,
  direction,
  lat,
  lng: -66.157,
  speedKmh: 20,
  heading: 90,
  recordedAt,
  plate: `P-${busId}`,
  routeLengthM: 4535,
  routeId: ROUTES[direction],
});

const lineBus = (
  busId: string,
  routeId: string,
  recordedAt: string,
  lat = -17.39,
): LineBusMoved => ({
  busId,
  lat,
  lng: -66.157,
  heading: 90,
  recordedAt,
  routeId,
});

const flush = () => new Promise((resolve) => setTimeout(resolve));

describe('LiveTrackingService', () => {
  let fake: FakeHubConnection;
  let service: LiveTrackingService;
  let hubUrl: string | undefined;

  beforeEach(async () => {
    fake = new FakeHubConnection();
    fake.snapshots = {
      Outbound: [bus('b001', 'Outbound', '2026-12-03T14:05:10.000Z')],
      Inbound: [bus('b002', 'Inbound', '2026-12-03T14:05:12.000Z')],
    };
    TestBed.configureTestingModule({
      providers: [
        LiveTrackingService,
        { provide: API_BASE_URL, useValue: 'http://api.test' },
        {
          provide: HUB_CONNECTION_FACTORY,
          useValue: (url: string) => {
            hubUrl = url;
            return fake as unknown as HubConnection;
          },
        },
      ],
    });
    service = TestBed.inject(LiveTrackingService);
    await service.start();
  });

  it('se une a la línea 105 en ambos sentidos y aplica la foto inicial', () => {
    expect(hubUrl).toBe('http://api.test/hubs/tracking');
    expect(service.status()).toBe('connected');
    expect(fake.joinCalls()).toEqual([
      [POC_LINE_ID, 'Outbound'],
      [POC_LINE_ID, 'Inbound'],
    ]);
    expect(service.buses().map((b) => b.busId)).toEqual(['b001', 'b002']);
  });

  it('actualiza un bus con un LineBusMoved más reciente y completa línea, sentido, placa y largo de ruta', () => {
    fake.emit('LineBusMoved', lineBus('b001', 'ruta-ida', '2026-12-03T14:05:15.000Z', -17.4));

    const b001 = service.buses().find((b) => b.busId === 'b001');
    expect(b001).toEqual({
      ...lineBus('b001', 'ruta-ida', '2026-12-03T14:05:15.000Z', -17.4),
      lineId: POC_LINE_ID,
      direction: 'Outbound',
      plate: 'P-b001',
      routeLengthM: 4535,
    });
  });

  it('no escucha BusMoved: el grupo de la línea solo recibe LineBusMoved', () => {
    expect([...fake.handlers.keys()].sort()).toEqual(['BusRemoved', 'LineBusMoved']);
  });

  it('ignora un LineBusMoved más viejo que el conocido', () => {
    fake.emit('LineBusMoved', lineBus('b001', 'ruta-ida', '2026-12-03T14:05:15.000Z', -17.4));
    fake.emit('LineBusMoved', lineBus('b001', 'ruta-ida', '2026-12-03T14:05:05.000Z', -17.1));

    const b001 = service.buses().find((b) => b.busId === 'b001');
    expect(b001?.lat).toBe(-17.4);
  });

  it('vuelve a llamar JoinLine en ambos sentidos al reconectar y toma la foto nueva', async () => {
    fake.snapshots = {
      Outbound: [bus('b001', 'Outbound', '2026-12-03T14:06:00.000Z')],
      Inbound: [bus('b003', 'Inbound', '2026-12-03T14:06:00.000Z')],
    };

    fake.simulateReconnect();
    await flush();

    expect(service.status()).toBe('connected');
    expect(service.reconnects()).toBe(1);
    expect(fake.joinCalls().slice(2)).toEqual([
      [POC_LINE_ID, 'Outbound'],
      [POC_LINE_ID, 'Inbound'],
    ]);
    expect(service.buses().map((b) => b.busId)).toEqual(['b001', 'b003']);
  });

  it('al reconectar conserva la posición más reciente si la foto trae una más vieja', async () => {
    fake.emit('LineBusMoved', lineBus('b001', 'ruta-ida', '2026-12-03T14:07:00.000Z', -17.4));
    fake.snapshots = { Outbound: [bus('b001', 'Outbound', '2026-12-03T14:06:00.000Z', -17.1)] };

    fake.simulateReconnect();
    await flush();

    expect(service.buses()).toHaveLength(1);
    expect(service.buses()[0].lat).toBe(-17.4);
  });

  it('acepta un LineBusMoved con todos sus campos', () => {
    fake.emit('LineBusMoved', {
      ...lineBus('b001', 'ruta-ida', '2026-12-03T14:05:15.000Z'),
      speedKmh: 21.5,
      internalNumber: '12',
      progressM: 1830,
      avgSpeedKmh: 18.2,
      occupancy: 'Full',
    } satisfies LineBusMoved);

    const b001 = service.buses().find((b) => b.busId === 'b001');
    expect(b001?.internalNumber).toBe('12');
    expect(b001?.occupancy).toBe('Full');
    expect(b001?.progressM).toBe(1830);
  });

  it('con una ruta del otro sentido pasa el bus a ese sentido y no conserva el largo de la ruta anterior', () => {
    fake.emit('LineBusMoved', lineBus('b001', 'ruta-vuelta', '2026-12-03T14:05:20.000Z'));

    const b001 = service.buses().find((b) => b.busId === 'b001');
    expect(b001?.direction).toBe('Inbound');
    expect(b001?.routeLengthM).toBeUndefined();
  });

  it('con un bus desconocido de una ruta desconocida vuelve a pedir la foto y lo toma de ahí', async () => {
    fake.snapshots = {
      Outbound: [bus('b001', 'Outbound', '2026-12-03T14:05:10.000Z')],
      Inbound: [
        bus('b002', 'Inbound', '2026-12-03T14:05:12.000Z'),
        { ...bus('b004', 'Inbound', '2026-12-03T14:05:30.000Z'), routeId: 'ruta-nueva' },
      ],
    };

    fake.emit('LineBusMoved', lineBus('b004', 'ruta-nueva', '2026-12-03T14:05:30.000Z'));
    fake.emit('LineBusMoved', lineBus('b004', 'ruta-nueva', '2026-12-03T14:05:30.000Z'));
    await flush();

    expect(fake.joinCalls()).toHaveLength(4);
    expect(service.buses().find((b) => b.busId === 'b004')?.direction).toBe('Inbound');
    fake.emit('LineBusMoved', lineBus('b004', 'ruta-nueva', '2026-12-03T14:05:40.000Z', -17.5));
    expect(service.buses().find((b) => b.busId === 'b004')?.lat).toBe(-17.5);
    expect(fake.joinCalls()).toHaveLength(4);
  });

  it('saca el bus al recibir BusRemoved por fin de turno', () => {
    fake.emit('BusRemoved', {
      busId: 'b001',
      lineId: POC_LINE_ID,
      direction: 'Outbound',
      reason: 'ShiftEnded',
    } satisfies BusRemoved);

    expect(service.buses().map((b) => b.busId)).toEqual(['b002']);
  });

  it('no saca el bus si ya llegó su LineBusMoved del sentido nuevo antes del BusRemoved', () => {
    fake.emit('LineBusMoved', lineBus('b001', 'ruta-vuelta', '2026-12-03T14:05:20.000Z'));
    fake.emit('BusRemoved', {
      busId: 'b001',
      lineId: POC_LINE_ID,
      direction: 'Outbound',
      reason: 'DirectionChanged',
    } satisfies BusRemoved);

    const b001 = service.buses().find((b) => b.busId === 'b001');
    expect(b001?.direction).toBe('Inbound');
  });

  it('ignora un BusRemoved de un bus desconocido o de otra línea', () => {
    fake.emit('BusRemoved', {
      busId: 'b999',
      lineId: POC_LINE_ID,
      direction: 'Outbound',
      reason: 'ShiftEnded',
    } satisfies BusRemoved);
    fake.emit('BusRemoved', {
      busId: 'b002',
      lineId: 'otra-linea',
      direction: 'Inbound',
      reason: 'ShiftEnded',
    } satisfies BusRemoved);

    expect(service.buses().map((b) => b.busId)).toEqual(['b001', 'b002']);
  });

  it('muestra el error line-not-found con el texto en español', async () => {
    const hubError = new Error(
      "An unexpected error occurred invoking 'JoinLine' on the server. HubException: line-not-found: La línea no existe o no está disponible.",
    );
    fake.joinErrors = { Outbound: hubError, Inbound: hubError };

    fake.simulateReconnect();
    await flush();

    expect(service.lineNotFound()).toBe(true);
    expect(service.lastError()).toBe('La línea no existe o no está disponible.');
  });

  it('con otro error al unirse muestra el mensaje y conserva los buses del sentido que sí respondió', async () => {
    fake.joinErrors = { Inbound: new Error('too-many-lines: Demasiadas líneas.') };
    fake.snapshots = { Outbound: [bus('b003', 'Outbound', '2026-12-03T14:06:00.000Z')] };

    fake.simulateReconnect();
    await flush();

    expect(service.lineNotFound()).toBe(false);
    expect(service.lastError()).toBe('too-many-lines: Demasiadas líneas.');
    expect(service.buses().map((b) => b.busId)).toEqual(['b001', 'b002', 'b003']);
  });

  it('limpia el aviso de línea inexistente cuando la línea vuelve a responder', async () => {
    fake.joinErrors = { Outbound: new Error('HubException: line-not-found: x') };
    fake.simulateReconnect();
    await flush();
    expect(service.lineNotFound()).toBe(true);

    fake.joinErrors = {};
    fake.simulateReconnect();
    await flush();

    expect(service.lineNotFound()).toBe(false);
    expect(service.lastError()).toBeNull();
  });

  it('muestra "reconectando" mientras la conexión se recupera', () => {
    fake.simulateReconnecting(new Error('corte'));
    expect(service.status()).toBe('reconnecting');
    expect(service.lastError()).toBe('corte');
  });
});
