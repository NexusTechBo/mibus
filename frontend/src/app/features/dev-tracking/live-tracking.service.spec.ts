import { TestBed } from '@angular/core/testing';
import { HubConnection } from '@microsoft/signalr';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { HUB_CONNECTION_FACTORY, LiveTrackingService } from './live-tracking.service';
import { BusMoved, Direction, POC_LINE_ID } from './tracking.models';

type Handler = (...args: never[]) => void;

/** Conexión falsa: registra los `invoke` y permite disparar eventos del servidor. */
class FakeHubConnection {
  readonly handlers = new Map<string, Handler>();
  readonly invocations: { method: string; args: unknown[] }[] = [];
  snapshots: Partial<Record<Direction, BusMoved[]>> = {};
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

const bus = (busId: string, direction: Direction, recordedAt: string, lat = -17.39): BusMoved => ({
  busId,
  lineId: POC_LINE_ID,
  direction,
  lat,
  lng: -66.157,
  speedKmh: 20,
  heading: 90,
  recordedAt,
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

  it('actualiza un bus con un BusMoved más reciente', () => {
    fake.emit('BusMoved', bus('b001', 'Outbound', '2026-12-03T14:05:15.000Z', -17.4));

    const b001 = service.buses().find((b) => b.busId === 'b001');
    expect(b001?.lat).toBe(-17.4);
    expect(b001?.recordedAt).toBe('2026-12-03T14:05:15.000Z');
  });

  it('ignora un BusMoved más viejo que el conocido', () => {
    fake.emit('BusMoved', bus('b001', 'Outbound', '2026-12-03T14:05:15.000Z', -17.4));
    fake.emit('BusMoved', bus('b001', 'Outbound', '2026-12-03T14:05:05.000Z', -17.1));

    const b001 = service.buses().find((b) => b.busId === 'b001');
    expect(b001?.lat).toBe(-17.4);
  });

  it('vuelve a llamar JoinLine en ambos sentidos al reconectar', async () => {
    fake.snapshots = { Outbound: [bus('b003', 'Outbound', '2026-12-03T14:06:00.000Z')] };

    fake.simulateReconnect();
    await flush();

    expect(service.status()).toBe('connected');
    expect(service.reconnects()).toBe(1);
    expect(fake.joinCalls().slice(2)).toEqual([
      [POC_LINE_ID, 'Outbound'],
      [POC_LINE_ID, 'Inbound'],
    ]);
    expect(service.buses().map((b) => b.busId)).toEqual(['b001', 'b002', 'b003']);
  });

  it('muestra "reconectando" mientras la conexión se recupera', () => {
    fake.simulateReconnecting(new Error('corte'));
    expect(service.status()).toBe('reconnecting');
    expect(service.lastError()).toBe('corte');
  });
});
