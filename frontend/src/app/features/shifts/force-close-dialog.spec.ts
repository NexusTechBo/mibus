import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ShiftDetailResponse } from '../../api/models/shift-detail-response';
import {
  clickBackdrop,
  dialogElement,
  findButton,
  inputByLabel,
  pressEscape,
  providePanelTesting,
  settle,
  shiftDetailResponse,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { CLOSE_NOTE_MAX_LENGTH, openForceClose } from './force-close-dialog';

describe('ForceCloseDialog', () => {
  let http: HttpTestingController;
  let result: Promise<ShiftDetailResponse | undefined>;

  beforeEach(async () => {
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    http = TestBed.inject(HttpTestingController);
    result = openForceClose(TestBed.inject(Dialog), {
      shiftId: 'turno-1',
      busLabel: 'bus 12',
      driverName: 'Carlos Mamani Quispe',
    });
    await settle();
  });

  afterEach(() => http.verify());

  function expectClose() {
    return http.expectOne(
      (req) => req.url === `${TEST_API}/admin/shifts/turno-1/force-close` && req.method === 'POST',
    );
  }

  it('explica qué pasará y cierra sin nota enviando null', async () => {
    const dialog = dialogElement()!;
    expect(dialog.textContent).toContain('Carlos Mamani Quispe');
    expect(dialog.textContent).toContain('bus 12');
    typeInto(inputByLabel('Nota (opcional)', dialog), '   ');
    await settle();
    findButton('Cerrar turno', dialog).click();
    await settle();
    const close = expectClose();
    expect(close.request.body).toEqual({ note: null });
    const closed = shiftDetailResponse({ status: 'ForceClosed', endedAt: '2026-12-15T14:00:00Z' });
    close.flush(closed);
    expect(await result).toEqual(closed);
    await settle();
    expect(dialogElement()).toBeNull();
  });

  it('envía la nota recortada', async () => {
    typeInto(inputByLabel('Nota (opcional)', dialogElement()!), '  Olvidó terminar el turno. ');
    await settle();
    findButton('Cerrar turno', dialogElement()!).click();
    await settle();
    const close = expectClose();
    expect(close.request.body).toEqual({ note: 'Olvidó terminar el turno.' });
    close.flush(shiftDetailResponse({ status: 'ForceClosed' }));
    await result;
  });

  it('no envía una nota demasiado larga', async () => {
    typeInto(
      inputByLabel('Nota (opcional)', dialogElement()!),
      'x'.repeat(CLOSE_NOTE_MAX_LENGTH + 1),
    );
    await settle();
    findButton('Cerrar turno', dialogElement()!).click();
    await settle();
    expect(dialogElement()!.textContent).toContain(
      `La nota no puede tener más de ${CLOSE_NOTE_MAX_LENGTH} caracteres.`,
    );
    http.expectNone(`${TEST_API}/admin/shifts/turno-1/force-close`);
  });

  it('no se cierra con Escape ni tocando fuera mientras se envía y muestra el error', async () => {
    findButton('Cerrar turno', dialogElement()!).click();
    await settle();
    const close = expectClose();
    expect(findButton('Cerrando…', dialogElement()!).disabled).toBe(true);
    pressEscape();
    clickBackdrop();
    await settle();
    expect(dialogElement()).not.toBeNull();
    close.flush(
      {
        type: 'shift-closed',
        detail: 'El turno ya estaba cerrado.',
      },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.textContent).toContain('El turno ya estaba cerrado.');
    pressEscape();
    await settle();
    expect(dialogElement()).toBeNull();
    expect(await result).toBeUndefined();
  });
});
