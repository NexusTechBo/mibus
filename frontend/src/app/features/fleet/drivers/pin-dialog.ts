import { Dialog } from '@angular/cdk/dialog';
import { OneTimeSecretData, showOneTimeSecret } from '../../../shared/ui/one-time-secret-dialog';

export interface PinDialogData {
  driverName: string;
  pin: string;
  reason: 'created' | 'reset';
}

export function pinSecret(data: PinDialogData): OneTimeSecretData {
  return {
    title: data.reason === 'created' ? 'Chofer registrado' : 'PIN restablecido',
    lead: 'PIN de',
    subject: data.driverName,
    leadEnd: 'para entrar a la app del chofer con su CI:',
    secret: data.pin,
    kind: 'pin',
    instructions: 'Anótelo o cópielo ahora y entrégueselo al chofer en persona.',
    recovery: 'si se pierde, restablézcalo.',
    note: data.reason === 'reset' ? 'Las sesiones abiertas del chofer se cerraron.' : undefined,
    copyLabel: 'Copiar PIN',
    copiedMessage:
      'PIN copiado. Queda en el portapapeles de este equipo hasta que copie otra cosa: no lo pegue en chats ni correos.',
    doneLabel: 'Listo, ya lo anoté',
  };
}

export function showPin(dialog: Dialog, data: PinDialogData): Promise<unknown> {
  return showOneTimeSecret(dialog, pinSecret(data));
}
