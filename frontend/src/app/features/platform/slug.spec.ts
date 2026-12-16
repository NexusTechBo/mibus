import { SLUG_MAX_LENGTH, SLUG_PATTERN, slugify } from './slug';

describe('slugify', () => {
  it('pasa a minúsculas, quita tildes y une las palabras con guiones', () => {
    expect(slugify('Sindicato Mixto de Transporte “Pío XII”')).toBe(
      'sindicato-mixto-de-transporte-pio-xii',
    );
    expect(slugify('Cooperativa Señor de Exaltación')).toBe('cooperativa-senor-de-exaltacion');
  });

  it('descarta símbolos y guiones repetidos o en los extremos', () => {
    expect(slugify('  --Línea 105 & 210!!  ')).toBe('linea-105-210');
    expect(slugify('***')).toBe('');
  });

  it('respeta el largo máximo sin terminar en guion', () => {
    const slug = slugify(`${'a'.repeat(SLUG_MAX_LENGTH - 1)} bcd`);
    expect(slug.length).toBeLessThanOrEqual(SLUG_MAX_LENGTH);
    expect(slug.endsWith('-')).toBe(false);
    expect(SLUG_PATTERN.test(slug)).toBe(true);
  });
});
