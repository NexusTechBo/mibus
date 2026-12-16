import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MAP_ADAPTER_FACTORY, MapAdapter, MapViewOptions } from './map-adapter';
import { FakeMapAdapter } from '../../testing/fake-map-adapter';
import { MapView } from './map-view';

@Component({
  imports: [MapView],
  template: `
    @if (show()) {
      <app-map-view label="Mapa de prueba" (ready)="adapter = $event" />
    }
  `,
})
class Host {
  readonly show = signal(true);
  adapter: MapAdapter | null = null;
}

describe('MapView', () => {
  let resolvers: { resolve: (a: MapAdapter) => void; reject: (e: unknown) => void }[];
  let calls: { container: HTMLElement; options: MapViewOptions }[];

  beforeEach(() => {
    resolvers = [];
    calls = [];
    TestBed.configureTestingModule({
      providers: [
        {
          provide: MAP_ADAPTER_FACTORY,
          useValue: (container: HTMLElement, options: MapViewOptions) => {
            calls.push({ container, options });
            return new Promise<MapAdapter>((resolve, reject) =>
              resolvers.push({ resolve, reject }),
            );
          },
        },
      ],
    });
  });

  async function settle(fixture: { whenStable(): Promise<unknown> }) {
    await Promise.resolve();
    await fixture.whenStable();
  }

  async function render() {
    const fixture = TestBed.createComponent(Host);
    await fixture.whenStable();
    return fixture;
  }

  it('crea el mapa centrado en Cochabamba y avisa cuando está listo', async () => {
    const fixture = await render();
    expect(calls).toHaveLength(1);
    expect(calls[0].options.center).toEqual([-66.157, -17.3935]);
    expect(fixture.nativeElement.textContent).toContain('Cargando el mapa');
    expect(calls[0].container.getAttribute('aria-label')).toBe('Mapa de prueba');

    const adapter = new FakeMapAdapter();
    resolvers[0].resolve(adapter);
    await settle(fixture);

    expect(fixture.componentInstance.adapter).toBe(adapter);
    expect(fixture.nativeElement.textContent).not.toContain('Cargando el mapa');
  });

  it('destruye el mapa al salir', async () => {
    const fixture = await render();
    const adapter = new FakeMapAdapter();
    resolvers[0].resolve(adapter);
    await fixture.whenStable();

    fixture.componentInstance.show.set(false);
    await fixture.whenStable();

    expect(adapter.destroyed).toBe(true);
  });

  it('destruye un mapa que termina de cargar después de salir', async () => {
    const fixture = await render();
    fixture.componentInstance.show.set(false);
    await fixture.whenStable();

    const adapter = new FakeMapAdapter();
    resolvers[0].resolve(adapter);
    await Promise.resolve();

    expect(adapter.destroyed).toBe(true);
    expect(fixture.componentInstance.adapter).toBeNull();
  });

  it('muestra el error y permite reintentar', async () => {
    const fixture = await render();
    resolvers[0].reject(new Error('sin red'));
    await settle(fixture);

    const element: HTMLElement = fixture.nativeElement;
    expect(element.querySelector('[role="alert"]')?.textContent).toContain(
      'No se pudo cargar el mapa',
    );
    element.querySelector<HTMLButtonElement>('button')!.click();
    await fixture.whenStable();

    expect(calls).toHaveLength(2);
    const adapter = new FakeMapAdapter();
    resolvers[1].resolve(adapter);
    await settle(fixture);
    expect(fixture.componentInstance.adapter).toBe(adapter);
  });

  describe('con ResizeObserver', () => {
    let observers: { callback: () => void; observed: Element[]; disconnected: boolean }[];
    const original = globalThis.ResizeObserver;

    beforeEach(() => {
      observers = [];
      globalThis.ResizeObserver = class {
        private readonly entry: {
          callback: () => void;
          observed: Element[];
          disconnected: boolean;
        };
        constructor(callback: () => void) {
          this.entry = { callback, observed: [], disconnected: false };
          observers.push(this.entry);
        }
        observe(target: Element) {
          this.entry.observed.push(target);
        }
        unobserve() {}
        disconnect() {
          this.entry.disconnected = true;
        }
      } as unknown as typeof ResizeObserver;
    });

    afterEach(() => {
      globalThis.ResizeObserver = original;
    });

    it('ajusta el mapa cuando cambia el tamaño del contenedor y deja de observar al salir', async () => {
      const fixture = await render();
      expect(observers).toHaveLength(0);
      const adapter = new FakeMapAdapter();
      const resize = vi.spyOn(adapter, 'resize');
      resolvers[0].resolve(adapter);
      await settle(fixture);

      expect(observers).toHaveLength(1);
      expect(observers[0].observed).toEqual([calls[0].container]);
      observers[0].callback();
      expect(resize).toHaveBeenCalledTimes(1);

      fixture.componentInstance.show.set(false);
      await settle(fixture);
      expect(observers[0].disconnected).toBe(true);
    });
  });
});
