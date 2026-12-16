import { Dialog } from '@angular/cdk/dialog';
import { TestBed } from '@angular/core/testing';
import {
  clickBackdrop,
  dialogElement,
  findButton,
  pressEscape,
  providePanelTesting,
  settle,
} from '../../testing/panel-testing';
import { showTemporaryPassword } from './one-time-secret-dialog';

describe('OneTimeSecretDialog', () => {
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
    const closed = showTemporaryPassword(TestBed.inject(Dialog), {
      title: 'Usuario creado',
      fullName: 'Rosa Quispe',
      email: 'rosa@central.bo',
      password: 'Tmp-8kQ2-x7Lm',
    });
    await settle();
    return { closed };
  }

  it('muestra la contraseña una vez y no se cierra con Escape ni tocando fuera', async () => {
    const { closed } = await open(() => Promise.resolve());
    const dialog = dialogElement()!;
    expect(dialog.textContent).toContain('Rosa Quispe');
    expect(dialog.textContent).toContain('rosa@central.bo');
    expect(dialog.textContent).toContain('no se volverá a mostrar');
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe(
      'Tmp-8kQ2-x7Lm',
    );
    pressEscape();
    clickBackdrop();
    await settle();
    expect(dialogElement()).not.toBeNull();
    findButton('Listo, ya la anoté').click();
    await closed;
    await settle();
    expect(dialogElement()).toBeNull();
    expect(document.body.textContent).not.toContain('Tmp-8kQ2-x7Lm');
  });

  it('no se cierra al usar Atrás o Adelante del navegador', async () => {
    await open(() => Promise.resolve());
    window.dispatchEvent(new PopStateEvent('popstate', { state: null }));
    window.dispatchEvent(new HashChangeEvent('hashchange'));
    await settle();
    expect(dialogElement()).not.toBeNull();
    expect(document.querySelector('[data-testid="secret"]')?.textContent?.trim()).toBe(
      'Tmp-8kQ2-x7Lm',
    );
  });

  it('copia la contraseña y advierte que queda en el portapapeles', async () => {
    const writeText = vi.fn(() => Promise.resolve());
    await open(writeText);
    findButton('Copiar contraseña').click();
    await settle();
    expect(writeText).toHaveBeenCalledWith('Tmp-8kQ2-x7Lm');
    expect(dialogElement()!.textContent).toContain('Queda en el portapapeles de este equipo');
  });

  it('pide anotarla a mano si no se puede copiar', async () => {
    await open(() => Promise.reject(new Error('denegado')));
    findButton('Copiar contraseña').click();
    await settle();
    expect(dialogElement()!.textContent).toContain('No se pudo copiar. Anótela a mano.');
  });
});
