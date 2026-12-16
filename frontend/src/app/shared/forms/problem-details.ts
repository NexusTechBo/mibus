import { HttpErrorResponse } from '@angular/common/http';
import { FieldTree, ValidationError } from '@angular/forms/signals';

export interface ProblemInfo {
  status: number;
  type: string | null;
  title: string | null;
  detail: string | null;
  errors: Record<string, string[]>;
  field: string | null;
  retryAfterSeconds: number | null;
}

export const SERVER_ERROR_KIND = 'server';

const CONNECTION_MESSAGE =
  'No se pudo conectar con el servidor. Revise su conexión e intente de nuevo.';
const TOO_MANY_REQUESTS_MESSAGE = 'Demasiados intentos. Espere un momento e intente de nuevo.';
const GENERIC_MESSAGE = 'Ocurrió un error inesperado. Intente de nuevo.';
const FORBIDDEN_MESSAGE = 'Su rol no permite realizar esta acción.';
const NOT_FOUND_MESSAGE = 'El registro ya no existe. Vuelva a cargar la lista.';

function asString(value: unknown): string | null {
  return typeof value === 'string' && value.trim() !== '' ? value : null;
}

function readErrors(value: unknown): Record<string, string[]> {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    return {};
  }
  const errors: Record<string, string[]> = {};
  for (const [key, messages] of Object.entries(value)) {
    const list = (Array.isArray(messages) ? messages : [messages])
      .map(asString)
      .filter((message): message is string => message !== null);
    if (list.length > 0) {
      errors[key] = list;
    }
  }
  return errors;
}

function readBody(raw: unknown): Record<string, unknown> {
  let value = raw;
  if (typeof value === 'string') {
    try {
      value = JSON.parse(value);
    } catch {
      return {};
    }
  }
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? (value as Record<string, unknown>)
    : {};
}

export function readProblem(error: unknown): ProblemInfo | null {
  if (!(error instanceof HttpErrorResponse)) {
    return null;
  }
  const body = readBody(error.error);
  const retryAfter = Number(error.headers?.get('Retry-After'));
  return {
    status: error.status,
    type: asString(body['type']),
    title: asString(body['title']),
    detail: asString(body['detail']),
    errors: readErrors(body['errors']),
    field: asString(body['field']),
    retryAfterSeconds: Number.isFinite(retryAfter) && retryAfter > 0 ? retryAfter : null,
  };
}

export function isProblem(error: unknown, status: number, type?: string): boolean {
  const problem = readProblem(error);
  return (
    problem !== null && problem.status === status && (type === undefined || problem.type === type)
  );
}

export function problemMessage(error: unknown): string {
  const problem = readProblem(error);
  if (problem === null) {
    return GENERIC_MESSAGE;
  }
  if (problem.status === 0) {
    return CONNECTION_MESSAGE;
  }
  if (problem.status === 429) {
    return problem.detail ?? TOO_MANY_REQUESTS_MESSAGE;
  }
  if (Object.keys(problem.errors).length > 0) {
    return problem.title ?? GENERIC_MESSAGE;
  }
  if (problem.status === 403 && problem.detail === null) {
    return FORBIDDEN_MESSAGE;
  }
  if (problem.status === 404 && problem.detail === null) {
    return NOT_FOUND_MESSAGE;
  }
  return problem.detail ?? problem.title ?? GENERIC_MESSAGE;
}

export function problemFieldPath(key: string): (string | number)[] {
  const path: (string | number)[] = [];
  for (const part of key.split('.')) {
    const match = /^([^[\]]*)((?:\[\d+\])*)$/.exec(part);
    if (!match) {
      return [];
    }
    if (match[1] !== '') {
      path.push(match[1].charAt(0).toLowerCase() + match[1].slice(1));
    }
    for (const index of match[2].matchAll(/\[(\d+)\]/g)) {
      path.push(Number(index[1]));
    }
  }
  return path;
}

function resolveField(
  root: FieldTree<unknown>,
  path: (string | number)[],
): FieldTree<unknown> | null {
  if (path.length === 0) {
    return null;
  }
  let current: unknown = root;
  for (const segment of path) {
    if (current === null || current === undefined) {
      return null;
    }
    current = (current as Record<string | number, unknown>)[segment];
  }
  return typeof current === 'function' ? (current as FieldTree<unknown>) : null;
}

export interface ProblemOverride {
  fieldTree?: FieldTree<unknown>;
  message?: string;
}

export function problemToFormErrors(
  error: unknown,
  form: FieldTree<unknown>,
  overrides: Record<string, ProblemOverride> = {},
): ValidationError.WithOptionalFieldTree[] {
  const problem = readProblem(error);
  const override = problem?.type ? overrides[problem.type] : undefined;
  if (override) {
    const message = override.message ?? problemMessage(error);
    return [
      override.fieldTree
        ? { kind: SERVER_ERROR_KIND, message, fieldTree: override.fieldTree }
        : { kind: SERVER_ERROR_KIND, message },
    ];
  }
  const fieldErrors = Object.entries(problem?.errors ?? {});
  if (fieldErrors.length === 0) {
    const message = problemMessage(error);
    const field = problem?.field ? resolveField(form, problemFieldPath(problem.field)) : null;
    return [
      field
        ? { kind: SERVER_ERROR_KIND, message, fieldTree: field }
        : { kind: SERVER_ERROR_KIND, message },
    ];
  }

  const result: ValidationError.WithOptionalFieldTree[] = [];
  const unmatched: string[] = [];
  for (const [key, messages] of fieldErrors) {
    const field = resolveField(form, problemFieldPath(key));
    for (const message of messages) {
      if (field) {
        result.push({ kind: SERVER_ERROR_KIND, message, fieldTree: field });
      } else {
        unmatched.push(message);
      }
    }
  }
  for (const message of unmatched) {
    result.push({ kind: SERVER_ERROR_KIND, message });
  }
  return result;
}

export const CONCURRENCY_CONFLICT_TYPE = 'concurrency-conflict';

export function isConcurrencyConflict(error: unknown): boolean {
  return isProblem(error, 409, CONCURRENCY_CONFLICT_TYPE);
}
