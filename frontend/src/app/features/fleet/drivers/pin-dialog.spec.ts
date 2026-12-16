import { Dialog } from '@angular/cdk/dialog';
import { TestBed } from '@angular/core/testing';
import {
  dialogElement,
  findButton,
  providePanelTesting,
  settle,
} from '../../../testing/panel-testing';
import { showPin } from './driver-dialogs';

describe('PinDialog', () => {
  const original = Object.getOwnPropertyDescriptor(navigator, 'clipboard');

  afterEach(() => {
    if (original) {
      Object.defineProperty(navigator, 'clipboard', original);
    } else {
      delete (navigator as { clipboard?: Clipboard }).clipboard;
    }
  });

  async function open(writeText: (text: string) => Promise<void>) {
    Object.defineProperty(navigator, 'clipboard', { value: { writeText }, configurable: true });
    TestBed.configureTestingModule({ providers: providePanelTesting() });
    void showPin(TestBed.inject(Dialog), {
      driverName: 'Rosa Quispe',
      pin: '482913',
      reason: 'reset',
    });
    await settle();
  }

  it('copia el PIN y advierte que queda en el portapapeles', async () => {
    const writeText = vi.fn(() => Promise.resolve());
    await open(writeText);
    expect(dialogElement()!.textContent).toContain('Las sesiones abiertas del chofer se cerraron.');
    findButton('Copiar PIN').click();
    await settle();
    expect(writeText).toHaveBeenCalledWith('482913');
    expect(dialogElement()!.textContent).toContain('Queda en el portapapeles de este equipo');
  });

  it('pide anotarlo a mano si no se puede copiar', async () => {
    await open(() => Promise.reject(new Error('denegado')));
    findButton('Copiar PIN').click();
    await settle();
    expect(dialogElement()!.textContent).toContain('No se pudo copiar. Anótelo a mano.');
  });
});
