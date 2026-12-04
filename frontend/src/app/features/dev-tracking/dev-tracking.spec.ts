import { TestBed } from '@angular/core/testing';
import { HubConnection } from '@microsoft/signalr';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { DevTracking } from './dev-tracking';
import { HUB_CONNECTION_FACTORY } from './live-tracking.service';
import { BusMoved, POC_LINE_ID } from './tracking.models';

const connectionJoining = (joinLine: () => Promise<BusMoved[]>) =>
  ({
    on: () => undefined,
    onreconnecting: () => undefined,
    onreconnected: () => undefined,
    onclose: () => undefined,
    start: async () => undefined,
    stop: async () => undefined,
    invoke: joinLine,
  }) as unknown as HubConnection;

let connection: HubConnection;

describe('DevTracking', () => {
  beforeEach(() => {
    connection = connectionJoining(async () => []);
    TestBed.configureTestingModule({
      providers: [
        { provide: API_BASE_URL, useValue: 'http://api.test' },
        { provide: HUB_CONNECTION_FACTORY, useValue: () => connection },
      ],
    });
  });

  async function render(): Promise<string> {
    const fixture = TestBed.createComponent(DevTracking);
    TestBed.tick();
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    fixture.destroy();
    return text;
  }

  it('muestra interno, placa, avance, velocidad promedio y ocupación de cada bus', async () => {
    const snapshot: BusMoved = {
      busId: 'b001',
      lineId: POC_LINE_ID,
      direction: 'Outbound',
      lat: -17.39,
      lng: -66.157,
      speedKmh: 20,
      heading: 90,
      recordedAt: '2026-12-03T14:05:10.000Z',
      internalNumber: '12',
      plate: '9001XYZ',
      progressM: 1830,
      routeLengthM: 4535,
      avgSpeedKmh: 18.2,
      occupancy: 'Full',
    };
    connection = connectionJoining(async () => [snapshot]);

    const text = await render();

    expect(text).toContain('9001XYZ');
    expect(text).toContain('40%');
    expect(text).toContain('18,2 km/h');
    expect(text).toContain('Lleno');
  });

  it('no consulta estadísticas del servidor', async () => {
    const text = await render();

    expect(text).not.toContain('Estadísticas');
    expect(text).toContain('Todavía no hay buses en la línea 105.');
  });

  it('avisa que la línea no existe si JoinLine responde line-not-found', async () => {
    connection = connectionJoining(async () => {
      throw new Error('HubException: line-not-found: La línea no existe o no está disponible.');
    });

    const text = await render();

    expect(text).toContain('La línea 105 no existe o no está disponible.');
    expect(text).toContain('Último error: La línea no existe o no está disponible.');
  });
});
