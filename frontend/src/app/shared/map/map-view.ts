import {
  afterNextRender,
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { MAP_ADAPTER_FACTORY, MapAdapter } from './map-adapter';
import { CITY_ZOOM, COCHABAMBA_CENTER } from './map-style';

type MapState = 'loading' | 'ready' | 'failed';

@Component({
  selector: 'app-map-view',
  template: `
    <div class="relative size-full">
      <div #container class="size-full" role="region" [attr.aria-label]="label()"></div>
      @switch (state()) {
        @case ('loading') {
          <p
            class="pointer-events-none absolute inset-0 flex items-center justify-center text-sm text-muted"
          >
            Cargando el mapa…
          </p>
        }
        @case ('failed') {
          <div
            class="absolute inset-0 flex flex-col items-center justify-center gap-3 bg-background p-4 text-center"
            role="alert"
          >
            <p class="text-sm text-muted">
              No se pudo cargar el mapa. Revise su conexión e intente de nuevo.
            </p>
            <button type="button" class="btn btn-secondary" (click)="retry()">Reintentar</button>
          </div>
        }
      }
    </div>
  `,
  host: { class: 'block overflow-hidden bg-divider' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class MapView {
  private readonly createAdapter = inject(MAP_ADAPTER_FACTORY);
  private readonly container = viewChild.required<ElementRef<HTMLElement>>('container');
  private adapter: MapAdapter | null = null;
  private resizeObserver: ResizeObserver | null = null;
  private destroyed = false;
  private attempt = 0;

  readonly label = input.required<string>();
  readonly ready = output<MapAdapter>();
  protected readonly state = signal<MapState>('loading');

  constructor() {
    afterNextRender(() => this.load());
    inject(DestroyRef).onDestroy(() => {
      this.destroyed = true;
      this.resizeObserver?.disconnect();
      this.adapter?.destroy();
      this.adapter = null;
    });
  }

  protected retry(): void {
    this.load();
  }

  private observeSize(): void {
    if (this.resizeObserver || typeof ResizeObserver === 'undefined') {
      return;
    }
    this.resizeObserver = new ResizeObserver(() => this.adapter?.resize());
    this.resizeObserver.observe(this.container().nativeElement);
  }

  private load(): void {
    const attempt = ++this.attempt;
    this.state.set('loading');
    this.createAdapter(this.container().nativeElement, {
      center: COCHABAMBA_CENTER,
      zoom: CITY_ZOOM,
    }).then(
      (adapter) => {
        if (this.destroyed || attempt !== this.attempt) {
          adapter.destroy();
          return;
        }
        this.adapter = adapter;
        this.observeSize();
        this.state.set('ready');
        this.ready.emit(adapter);
      },
      () => {
        if (!this.destroyed && attempt === this.attempt) {
          this.state.set('failed');
        }
      },
    );
  }
}
