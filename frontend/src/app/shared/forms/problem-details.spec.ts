import { HttpErrorResponse, HttpHeaders } from '@angular/common/http';
import { Injector, runInInjectionContext, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { form } from '@angular/forms/signals';
import {
  isProblem,
  problemFieldPath,
  problemMessage,
  problemToFormErrors,
  readProblem,
} from './problem-details';

function httpError(status: number, body: unknown, headers?: Record<string, string>) {
  return new HttpErrorResponse({
    status,
    error: body,
    headers: new HttpHeaders(headers),
    url: 'http://api.test/x',
  });
}

function buildForm() {
  const model = signal({
    name: '',
    rules: [
      { amountCents: 0, category: '' },
      { amountCents: 0, category: '' },
    ],
    landmarks: [{ name: '' }],
  });
  return runInInjectionContext(TestBed.inject(Injector), () => form(model));
}

describe('ProblemDetails', () => {
  it('lee el ProblemDetails de un cuerpo JSON o de texto', () => {
    const body = { type: 'invalid-credentials', title: 'Datos', detail: 'No son correctos.' };
    expect(readProblem(httpError(401, body))?.type).toBe('invalid-credentials');
    expect(readProblem(httpError(401, JSON.stringify(body)))?.detail).toBe('No son correctos.');
    expect(readProblem(httpError(500, 'no es json'))?.type).toBeNull();
    expect(readProblem(new Error('x'))).toBeNull();
  });

  it('lee Retry-After', () => {
    expect(readProblem(httpError(429, {}, { 'Retry-After': '30' }))?.retryAfterSeconds).toBe(30);
  });

  it('compara estado y tipo', () => {
    const error = httpError(409, { type: 'refresh-conflict' });
    expect(isProblem(error, 409, 'refresh-conflict')).toBe(true);
    expect(isProblem(error, 409)).toBe(true);
    expect(isProblem(error, 409, 'conflict')).toBe(false);
    expect(isProblem(error, 401)).toBe(false);
  });

  it('elige el mensaje para el usuario', () => {
    expect(problemMessage(httpError(0, null))).toContain('No se pudo conectar');
    expect(problemMessage(httpError(429, {}))).toContain('Demasiados intentos');
    expect(
      problemMessage(httpError(403, { title: 'Central suspendida', detail: 'Comuníquese.' })),
    ).toBe('Comuníquese.');
    expect(problemMessage(httpError(500, null))).toContain('error inesperado');
    expect(problemMessage(httpError(403, null))).toBe('Su rol no permite realizar esta acción.');
    expect(problemMessage(httpError(404, null))).toContain('ya no existe');
  });

  it('convierte claves camelCase anidadas en rutas de campos', () => {
    expect(problemFieldPath('newPassword')).toEqual(['newPassword']);
    expect(problemFieldPath('rules[0].amountCents')).toEqual(['rules', 0, 'amountCents']);
    expect(problemFieldPath('Landmarks[2].Name')).toEqual(['landmarks', 2, 'name']);
    expect(problemFieldPath('grid[1][2]')).toEqual(['grid', 1, 2]);
  });
});

describe('problemToFormErrors', () => {
  beforeEach(() => TestBed.configureTestingModule({}));

  it('ubica los errores en los campos, también dentro de listas', () => {
    const tree = buildForm();
    const errors = problemToFormErrors(
      httpError(400, {
        title: 'Los datos enviados no son válidos.',
        errors: {
          name: ['Ingrese el nombre.'],
          'rules[1].amountCents': ['El monto debe ser mayor a 0.', 'Otro mensaje.'],
          'landmarks[0].name': ['Falta el nombre.'],
        },
      }),
      tree,
    );

    expect(errors).toHaveLength(4);
    expect(errors[0]).toMatchObject({
      kind: 'server',
      message: 'Ingrese el nombre.',
      fieldTree: tree.name,
    });
    expect(errors[1].fieldTree).toBe(tree.rules[1].amountCents);
    expect(errors[2].fieldTree).toBe(tree.rules[1].amountCents);
    expect(errors[3].fieldTree).toBe(tree.landmarks[0].name);
  });

  it('deja en el formulario los errores de campos que no existen', () => {
    const tree = buildForm();
    const errors = problemToFormErrors(
      httpError(400, {
        errors: { desconocido: ['Algo falló.'], 'rules[9].amountCents': ['Fuera.'] },
      }),
      tree,
    );
    expect(errors).toEqual([
      { kind: 'server', message: 'Algo falló.' },
      { kind: 'server', message: 'Fuera.' },
    ]);
  });

  it('usa el detalle cuando no hay errores de validación', () => {
    const errors = problemToFormErrors(
      httpError(403, { type: 'tenant-suspended', detail: 'La central está suspendida.' }),
      buildForm(),
    );
    expect(errors).toEqual([{ kind: 'server', message: 'La central está suspendida.' }]);
  });

  it('permite redirigir un tipo de problema a un campo con otro mensaje', () => {
    const tree = buildForm();
    const errors = problemToFormErrors(httpError(401, { type: 'invalid-credentials' }), tree, {
      'invalid-credentials': { fieldTree: tree.name, message: 'No es correcto.' },
    });
    expect(errors).toEqual([{ kind: 'server', message: 'No es correcto.', fieldTree: tree.name }]);
  });

  it('ubica un dato duplicado en el campo que indica la extensión field', () => {
    const tree = buildForm();
    const errors = problemToFormErrors(
      httpError(409, {
        type: 'duplicate',
        title: 'Dato duplicado',
        detail: 'Esta placa ya está registrada.',
        field: 'name',
      }),
      tree,
    );
    expect(errors).toEqual([
      { kind: 'server', message: 'Esta placa ya está registrada.', fieldTree: tree.name },
    ]);
  });

  it('deja en el formulario un duplicado cuyo campo no existe', () => {
    const errors = problemToFormErrors(
      httpError(409, { type: 'duplicate', detail: 'Ya existe.', field: 'email' }),
      buildForm(),
    );
    expect(errors).toEqual([{ kind: 'server', message: 'Ya existe.' }]);
  });
});
