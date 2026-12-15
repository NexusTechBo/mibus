import {
  ChangeDetectionStrategy,
  Component,
  computed,
  ElementRef,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { CdkConnectedOverlay, CdkOverlayOrigin } from '@angular/cdk/overlay';
import { Listbox, Option } from '@angular/aria/listbox';
import { LineSelectionStore } from '../lines/line-selection.store';
import { Icon } from '../../shared/ui/icon';

let nextLineSelectorId = 0;

@Component({
  selector: 'app-line-selector',
  imports: [CdkConnectedOverlay, CdkOverlayOrigin, Listbox, Option, Icon],
  template: `
    @if (store.lines().length > 0) {
      <button
        #trigger
        type="button"
        cdkOverlayOrigin
        #origin="cdkOverlayOrigin"
        class="flex w-full items-center gap-2 rounded-button border border-sidebar-border bg-sidebar-card px-3 py-2.5 text-left text-white hover:border-sidebar-muted"
        aria-haspopup="listbox"
        [attr.aria-expanded]="open()"
        [attr.aria-controls]="open() ? listboxId : null"
        (click)="toggle()"
        (keydown.arrowDown)="openFromKeyboard($event)"
      >
        <span class="flex min-w-0 grow flex-col gap-0.5">
          <span class="text-xs text-sidebar-muted">Línea</span>
          <span class="truncate text-sm font-semibold">{{ selectedLabel() }}</span>
        </span>
        <app-icon name="chevronDown" [size]="18" class="text-sidebar-muted" />
      </button>

      <ng-template
        cdkConnectedOverlay
        [cdkConnectedOverlayOrigin]="origin"
        [cdkConnectedOverlayOpen]="open()"
        [cdkConnectedOverlayWidth]="overlayWidth()"
        (attach)="focusSelectedOption()"
        (detach)="close(true)"
        (overlayOutsideClick)="close(false)"
        (overlayKeydown)="onOverlayKeydown($event)"
      >
        <ul
          #listbox
          ngListbox
          [id]="listboxId"
          aria-label="Elegir línea"
          selectionMode="explicit"
          class="mt-1 max-h-72 w-full overflow-y-auto rounded-button border border-border bg-surface p-1 text-ink shadow-lg"
          [value]="selectedValue()"
          (valueChange)="choose($event)"
        >
          @for (line of store.lines(); track line.id) {
            <li
              ngOption
              [value]="line.id"
              [label]="line.code + ' · ' + line.name"
              class="flex min-h-11 cursor-pointer items-center gap-2 rounded-pill px-3 text-sm outline-none data-[active=true]:bg-background aria-selected:font-semibold aria-selected:text-primary-dark"
            >
              <span
                aria-hidden="true"
                class="size-2.5 shrink-0 rounded-full"
                [style.background-color]="line.color"
              ></span>
              <span class="grow truncate">{{ line.code }} · {{ line.name }}</span>
              @if (line.id === store.selectedLineId()) {
                <app-icon name="check" [size]="16" />
              }
            </li>
          }
        </ul>
      </ng-template>
    } @else if (store.isLoading()) {
      <p class="px-3 text-sm text-sidebar-muted" role="status">Cargando líneas…</p>
    } @else if (store.hasError()) {
      <div class="flex flex-col gap-1 px-3 text-sm text-sidebar-muted" role="alert">
        No se pudieron cargar las líneas.
        <button
          type="button"
          class="self-start font-semibold text-white underline"
          (click)="store.reload()"
        >
          Reintentar
        </button>
      </div>
    } @else {
      <p class="px-3 text-sm text-sidebar-muted">La central aún no tiene líneas.</p>
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class LineSelector {
  protected readonly store = inject(LineSelectionStore);
  protected readonly listboxId = `line-selector-${nextLineSelectorId++}`;
  protected readonly open = signal(false);

  private readonly trigger = viewChild<ElementRef<HTMLButtonElement>>('trigger');
  private readonly listbox = viewChild<ElementRef<HTMLElement>>('listbox');

  protected readonly selectedValue = computed(() => {
    const id = this.store.selectedLineId();
    return id ? [id] : [];
  });

  protected readonly selectedLabel = computed(() => {
    const line = this.store.selectedLine();
    return line ? `${line.code} · ${line.name}` : 'Elegir línea';
  });

  protected readonly overlayWidth = computed(() =>
    this.open() ? (this.trigger()?.nativeElement.offsetWidth ?? 240) : 240,
  );

  protected toggle(): void {
    this.open.update((open) => !open);
  }

  protected openFromKeyboard(event: Event): void {
    event.preventDefault();
    this.open.set(true);
  }

  protected choose(values: string[]): void {
    const lineId = values[0] ?? this.store.selectedLineId();
    if (lineId) {
      this.store.select(lineId);
    }
    this.close(true);
  }

  protected close(restoreFocus: boolean): void {
    if (!this.open()) {
      return;
    }
    this.open.set(false);
    if (restoreFocus) {
      this.trigger()?.nativeElement.focus();
    }
  }

  protected onOverlayKeydown(event: KeyboardEvent): void {
    if (event.key === 'Escape') {
      event.preventDefault();
    }
  }

  protected focusSelectedOption(): void {
    queueMicrotask(() => {
      const host = this.listbox()?.nativeElement;
      const option =
        host?.querySelector<HTMLElement>('[role="option"][aria-selected="true"]') ??
        host?.querySelector<HTMLElement>('[role="option"]');
      option?.focus();
    });
  }
}
