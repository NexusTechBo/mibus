import { Dialog } from '@angular/cdk/dialog';
import { HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AlertResponse } from '../../api/models/alert-response';
import {
  alertResponse,
  clickBackdrop,
  dialogElement,
  findButton,
  inputByLabel,
  pressEscape,
  providePanelTesting,
  settle,
  TEST_API,
  typeInto,
} from '../../testing/panel-testing';
import { openAcknowledgeAlert } from './acknowledge-dialog';
import { ACKNOWLEDGE_NOTE_MAX_LENGTH } from './alert-labels';

describe('AcknowledgeAlertDialog', () => {
  let http: HttpTestingController;
  let result: Promise<AlertResponse | undefined>;

  async function open(role: 'TenantAdmin' | 'TenantOperator' = 'TenantAdmin') {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    http = TestBed.inject(HttpTestingController);
    result = openAcknowledgeAlert(TestBed.inject(Dialog), alertResponse());
    await settle();
  }

  afterEach(() => http.verify());

  const expectAcknowledge = () =>
    http.expectOne(
      (req) => req.url === `${TEST_API}/admin/alerts/alerta-1/acknowledge` && req.method === 'POST',
    );

  it('explica que no la cierra y atiende sin nota enviando null', async () => {
    await open();
    const dialog = dialogElement()!;
    expect(dialog.textContent).toContain('Fuera de ruta');
    expect(dialog.textContent).toContain('Int. 27 (2001ABC) · línea 105');
    expect(dialog.textContent).toContain('Juana Vargas');
    expect(dialog.textContent).toContain('Atenderla no la cierra');
    typeInto(inputByLabel('Nota (opcional)', dialog), '   ');
    await settle();
    findButton('Marcar como atendida', dialog).click();
    await settle();
    const request = expectAcknowledge();
    expect(request.request.body).toEqual({ note: null });
    const saved = alertResponse({ acknowledgedAt: '2026-12-15T14:00:00Z' });
    request.flush(saved);
    expect(await result).toEqual(saved);
    await settle();
    expect(dialogElement()).toBeNull();
  });

  it('el operador también atiende y la nota va recortada', async () => {
    await open('TenantOperator');
    typeInto(inputByLabel('Nota (opcional)', dialogElement()!), '  Se llamó al chofer. ');
    await settle();
    findButton('Marcar como atendida', dialogElement()!).click();
    await settle();
    const request = expectAcknowledge();
    expect(request.request.body).toEqual({ note: 'Se llamó al chofer.' });
    request.flush(alertResponse({ acknowledgedAt: '2026-12-15T14:00:00Z' }));
    await result;
  });

  it('no envía una nota de más de 500 caracteres', async () => {
    await open();
    typeInto(
      inputByLabel('Nota (opcional)', dialogElement()!),
      'x'.repeat(ACKNOWLEDGE_NOTE_MAX_LENGTH + 1),
    );
    await settle();
    findButton('Marcar como atendida', dialogElement()!).click();
    await settle();
    expect(dialogElement()!.textContent).toContain('La nota no puede tener más de 500 caracteres.');
    http.expectNone(`${TEST_API}/admin/alerts/alerta-1/acknowledge`);
    pressEscape();
    await settle();
    expect(await result).toBeUndefined();
  });

  it('muestra en el diálogo el 409 de quien ya la atendió y no se cierra mientras envía', async () => {
    await open();
    findButton('Marcar como atendida', dialogElement()!).click();
    await settle();
    const request = expectAcknowledge();
    expect(findButton('Guardando…', dialogElement()!).disabled).toBe(true);
    pressEscape();
    clickBackdrop();
    await settle();
    expect(dialogElement()).not.toBeNull();
    request.flush(
      { type: 'conflict', detail: 'Ya la atendió Ana Rojas.' },
      { status: 409, statusText: 'Conflict' },
    );
    await settle();
    expect(dialogElement()!.textContent).toContain('Ya la atendió Ana Rojas.');
    findButton('Cancelar', dialogElement()!).click();
    await settle();
    expect(await result).toBeUndefined();
  });
});
