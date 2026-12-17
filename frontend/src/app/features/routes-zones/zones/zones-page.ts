import { Dialog } from '@angular/cdk/dialog';
import { BreakpointObserver } from '@angular/cdk/layout';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { firstValueFrom, map } from 'rxjs';
import { ZoneResponse } from '../../../api/models/zone-response';
import { ZoneStatus } from '../../../api/models/zone-status';
import { ZonesService } from '../../../api/services/zones.service';
import { PendingChanges } from '../../../shared/forms/pending-changes.guard';
import { problemMessage } from '../../../shared/forms/problem-details';
import { formatArea } from '../../../shared/geo/geo-measure';
import { LngLat } from '../../../shared/map/geojson';
import { MapAdapter } from '../../../shared/map/map-adapter';
import { MapView } from '../../../shared/map/map-view';
import { fetchAllPages, MAX_PAGE_SIZE } from '../../../shared/paging/all-pages';
import { confirmAction } from '../../../shared/ui/confirm-dialog';
import { EmptyState } from '../../../shared/ui/empty-state';
import { Icon } from '../../../shared/ui/icon';
import { ZONE_EFFECT_NOTICE, ZoneEditor } from './zone-editor';
import { ZoneMap, zoneRing } from './zone-map';

export const EDIT_ZONES_QUERY = '(min-width: 1024px)';
export const DISCARD_ZONE_CHANGES_MESSAGE =
  'Hay cambios sin guardar en la zona. ¿Quiere descartarlos?';

interface ZoneEditing {
  zone: ZoneResponse | null;
}

@Component({
  selector: 'app-zones-page',
  imports: [MapView, ZoneEditor, EmptyState, Icon],
  template: `
    <div class="flex flex-col gap-4">
      <div aria-live="polite" class="flex flex-col gap-2">
        @if (notice(); as message) {
          <p class="alert-info" role="status">{{ message }}</p>
        }
        @if (!canEdit()) {
          <p class="alert-info" role="status">Para editar las zonas use una computadora.</p>
        }
      </div>

      <div class="flex flex-wrap items-stretch gap-4">
        <div
          class="relative h-[55dvh] min-h-[360px] min-w-0 grow-[2] basis-[520px] overflow-hidden rounded-card border border-border lg:h-[600px]"
        >
          <app-map-view
            class="absolute inset-0"
            label="Mapa de las zonas tarifarias"
            (ready)="onMapReady($event)"
          />
        </div>

        <aside class="card flex min-w-0 grow basis-[320px] flex-col" aria-label="Zonas tarifarias">
          @if (editing(); as edit) {
            @if (adapter(); as mapAdapter) {
              <app-zone-editor
                [zone]="edit.zone"
                [adapter]="mapAdapter"
                [others]="otherActiveZones()"
                [readOnly]="!canEdit()"
                (saved)="onSaved($event, edit.zone === null)"
                (cancelled)="cancelEditing()"
                (highlightZone)="highlightedId.set($event)"
                (reviewRing)="reviewRing.set($event)"
              />
            }
          } @else {
            <div class="flex flex-col gap-3 border-b border-divider p-4">
              <div class="flex flex-wrap items-center justify-between gap-2">
                <div>
                  <h2 class="text-xl font-bold">Zonas tarifarias</h2>
                  @if (zonesResource.hasValue()) {
                    <p class="text-sm text-muted">{{ countText() }}</p>
                  }
                </div>
                @if (canEdit()) {
                  <button
                    type="button"
                    class="btn btn-primary"
                    [disabled]="!adapter()"
                    (click)="startCreating()"
                  >
                    <app-icon name="plus" [size]="18" />
                    Nueva zona
                  </button>
                }
              </div>
              <div class="flex gap-1" role="group" aria-label="Mostrar zonas">
                @for (option of statusOptions; track option.value) {
                  <button
                    type="button"
                    class="btn btn-sm"
                    [class.btn-primary]="status() === option.value"
                    [class.btn-secondary]="status() !== option.value"
                    [attr.aria-pressed]="status() === option.value"
                    (click)="status.set(option.value)"
                  >
                    {{ option.label }}
                  </button>
                }
              </div>
            </div>

            @if (zonesResource.status() === 'error') {
              <div class="flex flex-col items-start gap-3 p-4" role="alert">
                <p class="alert-danger">{{ errorMessage() }}</p>
                <button type="button" class="btn btn-secondary" (click)="zonesResource.reload()">
                  Reintentar
                </button>
              </div>
            } @else if (zonesResource.hasValue()) {
              @if (visibleZones().length === 0) {
                @if (status() === 'Active') {
                  <app-empty-state
                    icon="map"
                    heading="Aún no hay zonas tarifarias"
                    description="Las zonas definen los tramos de las tarifas: por ejemplo, Cercado y Quillacollo. No pueden superponerse."
                  >
                    @if (canEdit()) {
                      <button
                        type="button"
                        class="btn btn-primary"
                        [disabled]="!adapter()"
                        (click)="startCreating()"
                      >
                        <app-icon name="plus" [size]="18" />
                        Dibujar la primera zona
                      </button>
                    }
                  </app-empty-state>
                } @else {
                  <app-empty-state
                    icon="map"
                    heading="No hay zonas archivadas"
                    description="Las zonas archivadas ya no se usan para sugerir el tramo ni en tarifas nuevas."
                  />
                }
              } @else {
                <ul class="flex max-h-[480px] flex-col overflow-y-auto">
                  @for (zone of visibleZones(); track zone.id) {
                    <li
                      class="flex flex-col gap-2 border-t border-divider px-4 py-3 first:border-t-0"
                      [class.bg-primary-soft]="zone.id === selectedId()"
                      [attr.data-zone]="zone.name"
                    >
                      <div class="flex items-start justify-between gap-2">
                        <button
                          type="button"
                          class="min-w-0 text-left font-semibold hover:underline"
                          [attr.aria-label]="'Ver la zona ' + zone.name + ' en el mapa'"
                          (click)="focusZone(zone)"
                        >
                          {{ zone.name }}
                        </button>
                        <span
                          class="chip shrink-0"
                          [class]="
                            zone.status === 'Active'
                              ? 'bg-occupancy-empty-bg text-occupancy-empty'
                              : 'bg-divider text-label'
                          "
                          >{{ zone.status === 'Active' ? 'Activa' : 'Archivada' }}</span
                        >
                      </div>
                      <p class="text-sm text-muted">{{ areaText(zone) }}</p>
                      @if (canEdit() && zone.status === 'Active') {
                        <div class="flex flex-wrap gap-2">
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [disabled]="!adapter()"
                            [attr.aria-label]="'Editar la zona ' + zone.name"
                            (click)="startEditing(zone)"
                          >
                            Editar
                          </button>
                          <button
                            type="button"
                            class="btn btn-secondary btn-sm"
                            [attr.aria-label]="'Archivar la zona ' + zone.name"
                            (click)="archive(zone)"
                          >
                            Archivar
                          </button>
                        </div>
                      }
                    </li>
                  }
                </ul>
              }
            } @else {
              <p class="p-4 text-sm text-muted" role="status">Cargando zonas…</p>
            }
          }
        </aside>
      </div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ZonesPage implements PendingChanges {
  private readonly zonesService = inject(ZonesService);
  private readonly dialog = inject(Dialog);
  private readonly editor = viewChild(ZoneEditor);
  private readonly zoneMap = signal<ZoneMap | null>(null);
  private fitted = false;

  protected readonly statusOptions: { value: ZoneStatus; label: string }[] = [
    { value: 'Active', label: 'Activas' },
    { value: 'Archived', label: 'Archivadas' },
  ];

  protected readonly canEdit = toSignal(
    inject(BreakpointObserver)
      .observe(EDIT_ZONES_QUERY)
      .pipe(map((state) => state.matches)),
    { initialValue: false },
  );
  protected readonly adapter = signal<MapAdapter | null>(null);
  protected readonly status = signal<ZoneStatus>('Active');
  protected readonly editing = signal<ZoneEditing | null>(null);
  protected readonly notice = signal<string | null>(null);
  protected readonly selectedId = signal<string | null>(null);
  protected readonly highlightedId = signal<string | null>(null);
  protected readonly reviewRing = signal<LngLat[] | null>(null);

  protected readonly zonesResource = rxResource({
    stream: () =>
      fetchAllPages((page) => this.zonesService.listZones({ page, pageSize: MAX_PAGE_SIZE })),
  });

  private readonly zones = computed(() =>
    this.zonesResource.hasValue() ? this.zonesResource.value() : [],
  );
  private readonly activeZones = computed(() =>
    this.zones().filter((zone) => zone.status === 'Active'),
  );
  protected readonly visibleZones = computed(() =>
    this.zones().filter((zone) => zone.status === this.status()),
  );
  protected readonly otherActiveZones = computed(() => {
    const editingId = this.editing()?.zone?.id;
    return this.activeZones().filter((zone) => zone.id !== editingId);
  });
  protected readonly countText = computed(() => {
    const active = this.activeZones().length;
    const archived = this.zones().length - active;
    const activeText = active === 1 ? '1 activa' : `${active} activas`;
    return archived > 0
      ? `${activeText} · ${archived === 1 ? '1 archivada' : `${archived} archivadas`}`
      : activeText;
  });
  protected readonly errorMessage = computed(() => problemMessage(this.zonesResource.error()));

  constructor() {
    effect(() => {
      const zoneMap = this.zoneMap();
      if (!zoneMap) {
        return;
      }
      zoneMap.show(this.activeZones(), {
        hiddenId: this.editing()?.zone?.id ?? null,
        highlightedId: this.highlightedId() ?? this.selectedId(),
      });
      zoneMap.showReview(this.reviewRing());
      const archived = this.zones().find(
        (zone) => zone.id === this.selectedId() && zone.status === 'Archived',
      );
      zoneMap.showArchived(archived ? zoneRing(archived) : null);
    });
    effect(() => {
      const zoneMap = this.zoneMap();
      const active = this.activeZones();
      if (zoneMap && this.zonesResource.hasValue() && !this.fitted && active.length > 0) {
        this.fitted = true;
        untracked(() => zoneMap.fit(active.map(zoneRing)));
      }
    });
  }

  hasPendingChanges(): boolean {
    return this.editor()?.hasPendingChanges() ?? false;
  }

  protected areaText(zone: ZoneResponse): string {
    return formatArea(zone.areaM2);
  }

  protected onMapReady(adapter: MapAdapter): void {
    this.adapter.set(adapter);
    this.zoneMap.set(
      new ZoneMap(adapter, (zoneId) => {
        if (!this.editing()) {
          this.selectMapZone(zoneId);
        }
      }),
    );
  }

  private selectMapZone(zoneId: string): void {
    const zone = this.zones().find((item) => item.id === zoneId);
    if (zone && zone.status !== this.status()) {
      this.status.set(zone.status);
    }
    this.selectedId.set(zoneId);
  }

  protected focusZone(zone: ZoneResponse): void {
    this.selectedId.set(zone.id);
    this.zoneMap()?.fit([zoneRing(zone)]);
  }

  protected startCreating(): void {
    this.notice.set(null);
    this.selectedId.set(null);
    this.editing.set({ zone: null });
  }

  protected startEditing(zone: ZoneResponse): void {
    this.notice.set(null);
    this.selectedId.set(null);
    this.editing.set({ zone });
    this.zoneMap()?.fit([zoneRing(zone)]);
  }

  protected cancelEditing(): void {
    if (this.hasPendingChanges() && !window.confirm(DISCARD_ZONE_CHANGES_MESSAGE)) {
      return;
    }
    this.finishEditing();
  }

  protected onSaved(zone: ZoneResponse, created: boolean): void {
    this.finishEditing();
    this.status.set('Active');
    this.selectedId.set(zone.id);
    this.zonesResource.reload();
    this.notice.set(
      `Zona «${zone.name}» ${created ? 'creada' : 'guardada'}. ${ZONE_EFFECT_NOTICE}`,
    );
  }

  protected async archive(zone: ZoneResponse): Promise<void> {
    this.notice.set(null);
    const confirmed = await confirmAction(this.dialog, {
      title: `¿Archivar la zona «${zone.name}»?`,
      message:
        'Dejará de usarse para sugerir el tramo en la app del pasajero y no se podrá agregar a tarifas nuevas. Las zonas no se borran: quedará en la lista de archivadas. No se puede archivar si la usa un borrador de tarifas o una tarifa vigente o programada.',
      confirmLabel: 'Archivar',
      busyLabel: 'Archivando…',
      tone: 'danger',
      action: () => firstValueFrom(this.zonesService.archiveZone({ id: zone.id })),
    });
    if (confirmed) {
      if (this.selectedId() === zone.id) {
        this.selectedId.set(null);
      }
      this.zonesResource.reload();
      this.notice.set(`Zona «${zone.name}» archivada.`);
    }
  }

  private finishEditing(): void {
    this.editing.set(null);
    this.highlightedId.set(null);
    this.reviewRing.set(null);
  }
}
