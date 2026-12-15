import { maxLength, minLength, required, schema, validate } from '@angular/forms/signals';

export const PASSWORD_MIN_LENGTH = 10;
export const PASSWORD_MAX_LENGTH = 128;

export interface NewPasswordModel {
  newPassword: string;
  confirmPassword: string;
}

export function newPasswordSchema(currentEmail: () => string) {
  return schema<NewPasswordModel>((path) => {
    required(path.newPassword, { message: 'Ingrese la nueva contraseña.' });
    minLength(path.newPassword, PASSWORD_MIN_LENGTH, {
      message: `La contraseña debe tener al menos ${PASSWORD_MIN_LENGTH} caracteres.`,
    });
    maxLength(path.newPassword, PASSWORD_MAX_LENGTH, {
      message: `La contraseña no puede tener más de ${PASSWORD_MAX_LENGTH} caracteres.`,
    });
    validate(path.newPassword, ({ value }) => {
      const email = currentEmail().trim().toLowerCase();
      return email !== '' && value().trim().toLowerCase() === email
        ? { kind: 'same-as-email', message: 'La contraseña no puede ser igual al correo.' }
        : undefined;
    });
    required(path.confirmPassword, { message: 'Repita la nueva contraseña.' });
    validate(path.confirmPassword, ({ value, valueOf }) =>
      value() !== '' && value() !== valueOf(path.newPassword)
        ? { kind: 'mismatch', message: 'Las contraseñas no coinciden.' }
        : undefined,
    );
  });
}
