import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { HubConnection } from '@microsoft/signalr';
import { API_BASE_URL } from '../../core/config/api-base-url';
import { DevTracking } from './dev-tracking';
import { HUB_CONNECTION_FACTORY } from './live-tracking.service';

const idleConnection = {
  on: () => undefined,
  onreconnecting: () => undefined,
  onreconnected: () => undefined,
  onclose: () => undefined,
  start: async () => undefined,
  stop: async () => undefined,
  invoke: async () => [],
} as unknown as HubConnection;

describe('DevTracking', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: API_BASE_URL, useValue: 'http://api.test' },
        { provide: HUB_CONNECTION_FACTORY, useValue: () => idleConnection },
      ],
    });
  });

  async function renderWithStatsStatus(status: number): Promise<string> {
    const fixture = TestBed.createComponent(DevTracking);
    // `whenStable()` esperaría la petición pendiente: primero se dispara y se responde.
    TestBed.tick();
    TestBed.inject(HttpTestingController)
      .expectOne('http://api.test/poc/stats')
      .flush(null, { status, statusText: 'x' });
    await fixture.whenStable();
    const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
    fixture.destroy();
    return text;
  }

  it('avisa que las estadísticas solo están disponibles desde el servidor si responde 404', async () => {
    const text = await renderWithStatsStatus(404);
    expect(text).toContain('Estadísticas no disponibles: solo desde la máquina del servidor');
    expect(text).not.toContain('No se pudo consultar');
  });

  it('muestra un error genérico ante otros fallos', async () => {
    const text = await renderWithStatsStatus(500);
    expect(text).toContain('No se pudo consultar las estadísticas');
  });
});
