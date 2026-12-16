import { HttpTestingController } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { UserRole } from '../../api/models/user-role';
import {
  bodyText,
  dialogElement,
  findButton,
  inputByLabel,
  providePanelTesting,
  queryButton,
  settle,
  shiftDetailResponse,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { ShiftDetail } from './shift-detail';

describe('ShiftDetail', () => {
  let http: HttpTestingController;
  let fixture: ComponentFixture<ShiftDetail>;

  async function render(role: UserRole = 'TenantAdmin', shift = shiftDetailResponse()) {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(ShiftDetail);
    fixture.componentRef.setInput('id', shift.id);
    await settle();
    http.expectOne(`${TEST_API}/admin/shifts/${shift.id}`).flush(shift);
    flushTrack();
    await settle();
  }

  function flushTrack(tripId?: string) {
    const request = http.expectOne((req) => req.url === `${TEST_API}/admin/shifts/turno-1/track`);
    expect(request.request.params.get('tripId')).toBe(tripId ?? null);
    request.flush({
      shiftId: 'turno-1',
      tripId: tripId ?? null,
      from: '2026-12-15T12:00:00Z',
      to: '2026-12-15T14:00:00Z',
      pointCount: 3,
      geometry: {
        type: 'LineString',
        coordinates: [
          [-66.15, -17.39],
          [-66.16, -17.4],
        ],
      },
    });
  }

  afterEach(() => http.verify());

  it('muestra las vueltas con su distancia y el total', async () => {
    await render();
    const rows = fixture.nativeElement.querySelectorAll('tbody tr');
    expect(rows[0].textContent).toContain('Ida');
    expect(rows[0].textContent).toContain('12,3 km');
    expect(rows[0].textContent).toContain('1 h 10 min');
    expect(rows[1].textContent).toContain('En curso');
    expect(bodyText()).toContain('12,3 km (1 de 2 vueltas calculadas)');
    expect(bodyText()).toContain('desde la app del chofer');
    expect(bodyText()).toContain('Recorrido del turno');
  });

  it('muestra el recorrido de una vuelta', async () => {
    await render();
    findButton('Ver en el mapa la vuelta 1').click();
    await settle();
    flushTrack('vuelta-1');
    await settle();
    expect(bodyText()).toContain('Recorrido de la vuelta 1');
  });

  it('cierra a la fuerza con la nota y muestra el turno cerrado', async () => {
    await render();
    findButton('Cerrar a la fuerza').click();
    await settle();
    expect(dialogElement()!.textContent).toContain('Carlos Mamani Quispe');
    typeInto(inputByLabel('Nota (opcional)', dialogElement()!), '  Olvidó terminar el turno. ');
    await settle();
    findButton('Cerrar turno').click();
    await settle();
    const request = http.expectOne(`${TEST_API}/admin/shifts/turno-1/force-close`);
    expect(request.request.method).toBe('POST');
    expect(request.request.body).toEqual({ note: 'Olvidó terminar el turno.' });
    request.flush(
      shiftDetailResponse({
        status: 'ForceClosed',
        endedAt: '2026-12-15T14:00:00Z',
        closeNote: 'Olvidó terminar el turno.',
      }),
    );
    await settle();
    flushTrack();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(bodyText()).toContain('Turno cerrado.');
    expect(bodyText()).toContain('Cerrado por la central');
    expect(bodyText()).toContain('Olvidó terminar el turno.');
    expect(queryButton('Cerrar a la fuerza')).toBeNull();
  });

  it('envía la nota vacía como null', async () => {
    await render();
    findButton('Cerrar a la fuerza').click();
    await settle();
    findButton('Cerrar turno').click();
    await settle();
    const request = http.expectOne(`${TEST_API}/admin/shifts/turno-1/force-close`);
    expect(request.request.body).toEqual({ note: null });
    request.flush(
      { type: 'shift-closed', title: 'Turno terminado', detail: 'El turno ya terminó.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.querySelector('[role="alert"]')?.textContent).toContain(
      'El turno ya terminó.',
    );
  });

  it('el operador también puede cerrar a la fuerza', async () => {
    await render('TenantOperator');
    expect(queryButton('Cerrar a la fuerza')).not.toBeNull();
  });
});
