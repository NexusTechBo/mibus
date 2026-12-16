import { SetupData, setupProgress, setupSteps, SetupStepId } from './setup-steps';

const L105 = { id: 'linea-105', code: '105' };
const L210 = { id: 'linea-210', code: '210' };

function complete(overrides: Partial<SetupData> = {}): SetupData {
  return {
    activeLines: [L105],
    publishedRoutes: [
      { lineId: L105.id, direction: 'Outbound' },
      { lineId: L105.id, direction: 'Inbound' },
    ],
    fareTables: [{ lineId: L105.id, state: 'Current' }],
    ownerCount: 3,
    activeBusCount: 12,
    activeDriverCount: 15,
    userCount: 2,
    ...overrides,
  };
}

function step(data: SetupData, id: SetupStepId) {
  return setupSteps(data).find((item) => item.id === id)!;
}

describe('setupSteps', () => {
  it('marca completa una central con todo configurado', () => {
    const steps = setupSteps(complete());
    expect(steps.map((item) => item.id)).toEqual([
      'mfa',
      'line',
      'routes',
      'fares',
      'owners',
      'buses',
      'drivers',
      'users',
    ]);
    expect(steps.every((item) => item.done)).toBe(true);
    expect(setupProgress(steps)).toEqual({ done: 6, total: 6 });
    expect(step(complete(), 'buses').description).toBe('Hay 12 buses activos.');
  });

  it('señala la línea a la que le falta la ruta de vuelta', () => {
    const data = complete({
      activeLines: [L105, L210],
      publishedRoutes: [
        { lineId: L105.id, direction: 'Outbound' },
        { lineId: L105.id, direction: 'Inbound' },
        { lineId: L210.id, direction: 'Outbound' },
      ],
      fareTables: [
        { lineId: L105.id, state: 'Current' },
        { lineId: L210.id, state: 'Current' },
      ],
    });
    const routes = step(data, 'routes');
    expect(routes.done).toBe(false);
    expect(routes.pending).toEqual(['Línea 210: falta publicar la vuelta.']);
    expect(routes.link).toBe('/rutas');
  });

  it('acepta una tarifa programada y exige tarifa a cada línea activa', () => {
    const scheduled = complete({ fareTables: [{ lineId: L105.id, state: 'Scheduled' }] });
    expect(step(scheduled, 'fares').done).toBe(true);

    const onlyDraft = complete({
      fareTables: [
        { lineId: L105.id, state: 'Draft' },
        { lineId: L105.id, state: 'Superseded' },
      ],
    });
    const fares = step(onlyDraft, 'fares');
    expect(fares.done).toBe(false);
    expect(fares.pending).toEqual(['Línea 105: sin tarifa vigente ni programada.']);
    expect(fares.link).toBe('/tarifas');
  });

  it('sin buses ni choferes activos esos pasos quedan pendientes; los opcionales no cuentan', () => {
    const data = complete({ activeBusCount: 0, activeDriverCount: 0, ownerCount: 0, userCount: 1 });
    const steps = setupSteps(data);
    expect(step(data, 'buses').done).toBe(false);
    expect(step(data, 'buses').link).toBe('/flota/buses');
    expect(step(data, 'drivers').done).toBe(false);
    expect(step(data, 'owners')).toMatchObject({ done: false, optional: true });
    expect(step(data, 'users')).toMatchObject({ done: false, optional: true });
    expect(setupProgress(steps)).toEqual({ done: 4, total: 6 });
  });

  it('sin líneas activas, rutas y tarifas piden registrar una línea primero', () => {
    const data = complete({ activeLines: [], publishedRoutes: [], fareTables: [] });
    expect(step(data, 'mfa').done).toBe(true);
    expect(step(data, 'line').done).toBe(false);
    expect(step(data, 'routes')).toMatchObject({
      done: false,
      description: 'Primero registre una línea activa.',
    });
    expect(step(data, 'fares').done).toBe(false);
  });
});
