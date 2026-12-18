import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { AlertSettingsResponse } from '../../../api/models/alert-settings-response';
import {
  findButton,
  inputByLabel,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../../testing/panel-testing';
import { AlertSettingsForm, alertSettingsModel, alertSettingsRequest } from './alert-settings-form';

const URL = `${TEST_API}/admin/alert-settings`;

function settings(overrides: Partial<AlertSettingsResponse> = {}): AlertSettingsResponse {
  return {
    offRouteEnabled: true,
    offRouteM: 300,
    offRouteMinutes: 3,
    stoppedEnabled: true,
    stoppedMinutes: 10,
    terminalRadiusM: 300,
    noSignalEnabled: true,
    noSignalMinutes: 2,
    version: 0,
    ...overrides,
  };
}

describe('AlertSettingsForm', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<AlertSettingsForm>;

  const root = () => fixture.nativeElement as HTMLElement;
  const text = () => root().textContent?.replace(/\s+/g, ' ') ?? '';
  const field = (label: string) => inputByLabel(label, root());
  const save = async () => {
    findButton('Guardar umbrales', root()).click();
    await settle();
  };

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(AlertSettingsForm);
    await settle();
    http.expectOne(URL).flush(settings());
    await settle();
  });

  afterEach(() => http.verify());

  it('muestra los valores recomendados y guarda con la version', async () => {
    expect(text()).toContain('La central usa los valores recomendados.');
    expect(field('Distancia a la ruta').value).toBe('300');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);

    typeInto(field('Distancia a la ruta'), '500');
    typeInto(field('Minutos sin señal'), '5');
    await settle();
    expect(fixture.componentInstance.hasPendingChanges()).toBe(true);
    await save();

    const request = http.expectOne((r) => r.url === URL && r.method === 'PUT');
    expect(request.request.body).toEqual({
      offRouteEnabled: true,
      offRouteM: 500,
      offRouteMinutes: 3,
      stoppedEnabled: true,
      stoppedMinutes: 10,
      terminalRadiusM: 300,
      noSignalEnabled: true,
      noSignalMinutes: 5,
      version: 0,
    });
    request.flush(settings({ offRouteM: 500, noSignalMinutes: 5, version: 41 }));
    await settle();
    expect(text()).toContain('Umbrales guardados.');
    expect(text()).not.toContain('valores recomendados');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);

    typeInto(field('Minutos detenido'), '12');
    await settle();
    await save();
    const next = http.expectOne((r) => r.url === URL && r.method === 'PUT');
    expect(next.request.body.version).toBe(41);
    next.flush(settings({ offRouteM: 500, noSignalMinutes: 5, stoppedMinutes: 12, version: 42 }));
    await settle();
  });

  it('valida los rangos y enteros en el cliente', async () => {
    typeInto(field('Distancia a la ruta'), '50');
    typeInto(field('Minutos detenido'), '2,5');
    typeInto(field('Minutos sin señal'), '');
    await save();
    expect(text()).toContain('Ingrese un número entero de 100 a 2000 m.');
    expect(text()).toContain('Ingrese un número entero de 1 a 30 min.');
    http.expectNone((r) => r.url === URL && r.method === 'PUT');

    typeInto(field('Distancia a la ruta'), '150.5');
    await settle();
    await save();
    http.expectNone((r) => r.url === URL && r.method === 'PUT');
  });

  it('al apagar una alerta deshabilita sus campos y conserva el valor guardado', async () => {
    typeInto(field('Minutos sin señal'), '');
    const toggle = field('Avisar cuando un turno activo deja de enviar señal');
    toggle.checked = false;
    toggle.dispatchEvent(new Event('input'));
    toggle.dispatchEvent(new Event('change'));
    await settle();
    expect(field('Minutos sin señal').disabled).toBe(true);
    await save();
    const request = http.expectOne((r) => r.url === URL && r.method === 'PUT');
    expect(request.request.body.noSignalEnabled).toBe(false);
    expect(request.request.body.noSignalMinutes).toBe(2);
    request.flush(settings({ noSignalEnabled: false, version: 7 }));
    await settle();
  });

  it('al apagar una alerta con un valor inválido envía el valor guardado', async () => {
    typeInto(field('Distancia a la ruta'), '5000');
    typeInto(field('Minutos seguidos fuera de la ruta'), '4');
    const toggle = field('Avisar cuando un bus sale de su ruta');
    toggle.checked = false;
    toggle.dispatchEvent(new Event('input'));
    toggle.dispatchEvent(new Event('change'));
    await settle();
    await save();
    const request = http.expectOne((r) => r.url === URL && r.method === 'PUT');
    expect(request.request.body).toMatchObject({
      offRouteEnabled: false,
      offRouteM: 300,
      offRouteMinutes: 4,
    });
    request.flush(settings({ offRouteEnabled: false, offRouteMinutes: 4, version: 3 }));
    await settle();
  });

  it('con 409 vuelve a cargar y combina lo escrito con lo actual', async () => {
    typeInto(field('Distancia a la ruta'), '800');
    await settle();
    await save();
    http
      .expectOne((r) => r.url === URL && r.method === 'PUT')
      .flush(
        { type: 'concurrency-conflict', detail: 'Otro usuario cambió los umbrales.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle();
    expect(text()).toContain('Otro usuario cambió los umbrales.');

    findButton('Volver a cargar', root()).click();
    await settle();
    http
      .expectOne((r) => r.url === URL && r.method === 'GET')
      .flush(settings({ offRouteMinutes: 6, stoppedEnabled: false, version: 9 }));
    await settle();
    expect(text()).toContain('Se conservaron los campos que usted cambió');
    expect(field('Distancia a la ruta').value).toBe('800');
    expect(field('Minutos seguidos fuera de la ruta').value).toBe('6');

    await save();
    const retry = http.expectOne((r) => r.url === URL && r.method === 'PUT');
    expect(retry.request.body).toMatchObject({
      offRouteM: 800,
      offRouteMinutes: 6,
      stoppedEnabled: false,
      version: 9,
    });
    retry.flush(
      settings({ offRouteM: 800, offRouteMinutes: 6, stoppedEnabled: false, version: 10 }),
    );
    await settle();
  });

  it('los errores 400 van a su campo y Descartar vuelve a lo guardado', async () => {
    typeInto(field('Distancia a los extremos'), '900');
    await settle();
    await save();
    http
      .expectOne((r) => r.url === URL && r.method === 'PUT')
      .flush(
        {
          type: 'validation',
          errors: { terminalRadiusM: ['El radio no puede superar la mitad de la ruta.'] },
        },
        { status: 400, statusText: 'Bad Request' },
      );
    await settle();
    expect(text()).toContain('El radio no puede superar la mitad de la ruta.');

    findButton('Descartar cambios', root()).click();
    await settle();
    expect(field('Distancia a los extremos').value).toBe('300');
    expect(fixture.componentInstance.hasPendingChanges()).toBe(false);
  });

  it('alertSettingsRequest solo reemplaza valores inválidos de secciones apagadas', () => {
    const saved = settings({ version: 5 });
    const model = {
      ...alertSettingsModel(saved),
      offRouteEnabled: false,
      offRouteM: 2.5,
      stoppedMinutes: 99,
      noSignalEnabled: false,
      noSignalMinutes: null,
    };
    expect(alertSettingsRequest(model, saved)).toEqual({
      ...saved,
      offRouteEnabled: false,
      offRouteM: 300,
      stoppedMinutes: 99,
      noSignalEnabled: false,
      noSignalMinutes: 2,
    });
  });
});
