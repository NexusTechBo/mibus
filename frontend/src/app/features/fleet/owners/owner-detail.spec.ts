import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { OwnerDetailResponse } from '../../../api/models/owner-detail-response';
import { UserRole } from '../../../api/models/user-role';
import {
  dialogElement,
  findButton,
  providePanelTesting,
  queryButton,
  settle,
  TEST_API,
} from '../../../testing/panel-testing';
import { OwnerDetail } from './owner-detail';

function owner(overrides: Partial<OwnerDetailResponse> = {}): OwnerDetailResponse {
  return {
    id: 'prop-1',
    fullName: 'Luis Flores',
    ci: '5551234',
    phone: null,
    buses: [],
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 1,
    ...overrides,
  };
}

describe('OwnerDetail', () => {
  let http: HttpTestingController;

  async function render(role: UserRole = 'TenantAdmin', response = owner()) {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(OwnerDetail);
    fixture.componentRef.setInput('id', response.id);
    await settle();
    http.expectOne(`${TEST_API}/admin/owners/${response.id}`).flush(response);
    await settle();
  }

  afterEach(() => http.verify());

  it('elimina un propietario sin buses y vuelve a la lista', async () => {
    await render();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    findButton('Eliminar').click();
    await settle();
    findButton('Eliminar', dialogElement()!).click();
    await settle();
    const request = http.expectOne(`${TEST_API}/admin/owners/prop-1`);
    expect(request.request.method).toBe('DELETE');
    request.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    await settle();
    expect(navigate).toHaveBeenCalledWith(['/flota/propietarios'], {
      state: { notice: 'Propietario Luis Flores eliminado.' },
    });
  });

  it('muestra el 409 del backend cuando tiene buses', async () => {
    await render();
    findButton('Eliminar').click();
    await settle();
    findButton('Eliminar', dialogElement()!).click();
    await settle();
    http.expectOne(`${TEST_API}/admin/owners/prop-1`).flush(
      {
        type: 'conflict',
        detail:
          'El propietario tiene buses registrados (también cuentan los dados de baja) y no se puede eliminar.',
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.querySelector('[role="alert"]')?.textContent).toContain(
      'tiene buses registrados',
    );
  });

  it('no deja eliminar si ya se sabe que tiene buses', async () => {
    await render(
      'TenantAdmin',
      owner({
        buses: [
          {
            id: 'bus-12',
            internalNumber: '12',
            plate: '1893HKL',
            lineId: 'linea-105',
            lineCode: '105',
            status: 'Retired',
          },
        ],
      }),
    );
    expect(findButton('Eliminar').disabled).toBe(true);
    expect(document.body.textContent).toContain('también cuentan los dados de baja');
  });

  it('el operador no ve acciones', async () => {
    await render('TenantOperator');
    expect(queryButton('Editar')).toBeNull();
    expect(queryButton('Eliminar')).toBeNull();
  });
});
