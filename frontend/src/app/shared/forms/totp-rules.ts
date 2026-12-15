import { pattern, required, schema } from '@angular/forms/signals';

export const TOTP_LENGTH = 6;
export const WRONG_CODE_MESSAGE =
  'El código no es correcto o ya se usó. Espere el siguiente e intente de nuevo.';

export function normalizeTotp(code: string): string {
  return code.replace(/\s+/g, '');
}

export const totpCodeSchema = schema<string>((path) => {
  required(path, { message: 'Ingrese el código de 6 dígitos.' });
  pattern(path, /^\s*(\d\s*){6}$/, { message: 'El código debe tener 6 dígitos.' });
});
