import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import {
  disabled,
  form,
  FormField,
  max,
  min,
  required,
  SchemaPath,
  submit,
  validate,
} from '@angular/forms/signals';
import { firstValueFrom, map } from 'rxjs';
import { AlertSettingsResponse } from '../../../api/models/alert-settings-response';
import { UpdateAlertSettingsRequest } from '../../../api/models/update-alert-settings-request';
import { AlertsService } from '../../../api/services/alerts.service';
import { EditConflict } from '../../../shared/forms/concurrency';
import { PendingChanges } from '../../../shared/forms/pending-changes.guard';
import { problemMessage, problemToFormErrors } from '../../../shared/forms/problem-details';
import { ConflictNotice } from '../../../shared/ui/conflict-notice';
import { FormErrors } from '../../../shared/ui/form-errors';
import { NumberField } from '../../../shared/ui/number-field';

export const ALERT_SETTINGS_RANGES = {
  offRouteM: { min: 100, max: 2000 },
  offRouteMinutes: { min: 1, max: 30 },
  stoppedMinutes: { min: 3, max: 60 },
  terminalRadiusM: { min: 100, max: 1000 },
  noSignalMinutes: { min: 1, max: 30 },
} as const;

type NumericKey = keyof typeof ALERT_SETTINGS_RANGES;

export interface AlertSettingsModel {
  offRouteEnabled: boolean;
  offRouteM: number | null;
  offRouteMinutes: number | null;
  stoppedEnabled: boolean;
  stoppedMinutes: number | null;
  terminalRadiusM: number | null;
  noSignalEnabled: boolean;
  noSignalMinutes: number | null;
}

type AlertSettingsRecord = AlertSettingsResponse & { id: string };

const SETTINGS_ID = 'umbrales';

const EMPTY_MODEL: AlertSettingsModel = {
  offRouteEnabled: true,
  offRouteM: null,
  offRouteMinutes: null,
  stoppedEnabled: true,
  stoppedMinutes: null,
  terminalRadiusM: null,
  noSignalEnabled: true,
  noSignalMinutes: null,
};

export function alertSettingsModel(settings: AlertSettingsResponse): AlertSettingsModel {
  return {
    offRouteEnabled: settings.offRouteEnabled,
    offRouteM: settings.offRouteM,
    offRouteMinutes: settings.offRouteMinutes,
    stoppedEnabled: settings.stoppedEnabled,
    stoppedMinutes: settings.stoppedMinutes,
    terminalRadiusM: settings.terminalRadiusM,
    noSignalEnabled: settings.noSignalEnabled,
    noSignalMinutes: settings.noSignalMinutes,
  };
}

export function alertSettingsRequest(
  model: AlertSettingsModel,
  saved: AlertSettingsResponse,
): UpdateAlertSettingsRequest {
  const value = (key: NumericKey, enabled: boolean) => {
    const current = model[key];
    if (current === null || (!enabled && !isInRange(key, current))) {
      return saved[key];
    }
    return current;
  };
  return {
    offRouteEnabled: model.offRouteEnabled,
    offRouteM: value('offRouteM', model.offRouteEnabled),
    offRouteMinutes: value('offRouteMinutes', model.offRouteEnabled),
    stoppedEnabled: model.stoppedEnabled,
    stoppedMinutes: value('stoppedMinutes', model.stoppedEnabled),
    terminalRadiusM: value('terminalRadiusM', model.stoppedEnabled),
    noSignalEnabled: model.noSignalEnabled,
    noSignalMinutes: value('noSignalMinutes', model.noSignalEnabled),
    version: saved.version,
  };
}

function isInRange(key: NumericKey, value: number): boolean {
  const range = ALERT_SETTINGS_RANGES[key];
  return Number.isInteger(value) && value >= range.min && value <= range.max;
}

function rangeRules(path: SchemaPath<number | null>, key: NumericKey, unit: string): void {
  const range = ALERT_SETTINGS_RANGES[key];
  const message = `Ingrese un número entero de ${range.min} a ${range.max} ${unit}.`;
  required(path, { message });
  min(path, range.min, { message });
  max(path, range.max, { message });
  validate(path, ({ value }) => {
    const current = value();
    return current !== null && !Number.isInteger(current)
      ? { kind: 'integer', message }
      : undefined;
  });
}

@Component({
  selector: 'app-alert-settings-form',
  imports: [FormField, NumberField, ConflictNotice, FormErrors],
  template: `
    @if (settingsResource.status() === 'error' && !loaded()) {
      <div class="flex flex-col items-start gap-3" role="alert">
        <p class="alert-danger">{{ loadError() }}</p>
        <button type="button" class="btn btn-secondary" (click)="settingsResource.reload()">
          Reintentar
        </button>
      </div>
    } @else if (!loaded()) {
      <p class="text-sm text-muted" role="status">Cargando umbrales…</p>
    } @else {
      <form class="flex flex-col gap-4" novalidate (submit)="onSubmit($event)">
        <div class="flex flex-col gap-1">
          <h2 class="text-lg font-bold">Umbrales de alertas</h2>
          <p class="text-sm text-muted">
            Valen para todas las líneas de la central. El sistema revisa los buses cada 30 segundos:
            un cambio aplica desde la siguiente revisión.
          </p>
          @if (usesDefaults()) {
            <p class="text-sm text-muted">La central usa los valores recomendados.</p>
          }
        </div>

        <fieldset class="card flex flex-col gap-3 p-4">
          <legend class="sr-only">Fuera de ruta</legend>
          <label class="flex min-h-11 items-center gap-2 text-[15px] font-semibold">
            <input
              type="checkbox"
              class="size-5 accent-primary"
              [formField]="settingsForm.offRouteEnabled"
            />
            Avisar cuando un bus sale de su ruta
          </label>
          <div class="grid gap-3 sm:grid-cols-2">
            <app-number-field
              [field]="settingsForm.offRouteM"
              label="Distancia a la ruta (metros)"
              hint="De 100 a 2000 m."
            />
            <app-number-field
              [field]="settingsForm.offRouteMinutes"
              label="Minutos seguidos fuera de la ruta"
              hint="De 1 a 30 min."
            />
          </div>
        </fieldset>

        <fieldset class="card flex flex-col gap-3 p-4">
          <legend class="sr-only">Detenido</legend>
          <label class="flex min-h-11 items-center gap-2 text-[15px] font-semibold">
            <input
              type="checkbox"
              class="size-5 accent-primary"
              [formField]="settingsForm.stoppedEnabled"
            />
            Avisar cuando un bus se detiene en mitad del recorrido
          </label>
          <div class="grid gap-3 sm:grid-cols-2">
            <app-number-field
              [field]="settingsForm.stoppedMinutes"
              label="Minutos detenido"
              hint="De 3 a 60 min."
            />
            <app-number-field
              [field]="settingsForm.terminalRadiusM"
              label="Distancia a los extremos sin aviso (metros)"
              hint="De 100 a 1000 m. Cerca del inicio y del final de la ruta esperar es normal."
            />
          </div>
        </fieldset>

        <fieldset class="card flex flex-col gap-3 p-4">
          <legend class="sr-only">Sin señal</legend>
          <label class="flex min-h-11 items-center gap-2 text-[15px] font-semibold">
            <input
              type="checkbox"
              class="size-5 accent-primary"
              [formField]="settingsForm.noSignalEnabled"
            />
            Avisar cuando un turno activo deja de enviar señal
          </label>
          <div class="grid gap-3 sm:grid-cols-2">
            <app-number-field
              [field]="settingsForm.noSignalMinutes"
              label="Minutos sin señal"
              hint="De 1 a 30 min. En zonas con poca cobertura conviene un valor más alto."
            />
          </div>
        </fieldset>

        <app-conflict-notice
          [message]="conflict.message()"
          [notice]="conflict.notice()"
          [reloading]="conflict.reloading()"
          (reload)="conflict.reload()"
        />
        <div aria-live="polite">
          @if (saved(); as message) {
            <p class="alert-info" role="status">{{ message }}</p>
          }
        </div>
        <app-form-errors [form]="settingsForm" />
        <div class="flex flex-wrap justify-end gap-2">
          <button
            type="button"
            class="btn btn-secondary"
            [disabled]="!pending() || settingsForm().submitting()"
            (click)="discard()"
          >
            Descartar cambios
          </button>
          <button type="submit" class="btn btn-primary" [disabled]="settingsForm().submitting()">
            {{ settingsForm().submitting() ? 'Guardando…' : 'Guardar umbrales' }}
          </button>
        </div>
      </form>
    }
  `,
  host: { '(window:beforeunload)': 'onBeforeUnload($event)' },
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AlertSettingsForm implements PendingChanges {
  private readonly alerts = inject(AlertsService);

  protected readonly settingsResource = rxResource({
    stream: () => this.fetchSettings(),
  });
  protected readonly loadError = computed(() => problemMessage(this.settingsResource.error()));
  protected readonly saved = signal<string | null>(null);

  protected readonly model = signal<AlertSettingsModel>(EMPTY_MODEL);
  protected readonly conflict = new EditConflict<AlertSettingsRecord, AlertSettingsModel>(
    null,
    this.model,
    alertSettingsModel,
    () => firstValueFrom(this.fetchSettings()),
  );
  protected readonly loaded = computed(() => this.conflict.record() !== null);
  protected readonly usesDefaults = computed(() => this.conflict.record()?.version === 0);
  protected readonly pending = computed(
    () =>
      this.loaded() && JSON.stringify(this.model()) !== JSON.stringify(this.conflict.baseline()),
  );

  protected readonly settingsForm = form(this.model, (path) => {
    rangeRules(path.offRouteM, 'offRouteM', 'm');
    rangeRules(path.offRouteMinutes, 'offRouteMinutes', 'min');
    rangeRules(path.stoppedMinutes, 'stoppedMinutes', 'min');
    rangeRules(path.terminalRadiusM, 'terminalRadiusM', 'm');
    rangeRules(path.noSignalMinutes, 'noSignalMinutes', 'min');
    disabled(path.offRouteM, { when: ({ valueOf }) => !valueOf(path.offRouteEnabled) });
    disabled(path.offRouteMinutes, { when: ({ valueOf }) => !valueOf(path.offRouteEnabled) });
    disabled(path.stoppedMinutes, { when: ({ valueOf }) => !valueOf(path.stoppedEnabled) });
    disabled(path.terminalRadiusM, { when: ({ valueOf }) => !valueOf(path.stoppedEnabled) });
    disabled(path.noSignalMinutes, { when: ({ valueOf }) => !valueOf(path.noSignalEnabled) });
  });

  constructor() {
    effect(() => {
      if (this.settingsResource.hasValue()) {
        const record = this.settingsResource.value();
        untracked(() => this.conflict.reset(record));
      }
    });
  }

  hasPendingChanges(): boolean {
    return this.pending();
  }

  protected onBeforeUnload(event: BeforeUnloadEvent): void {
    if (this.pending()) {
      event.preventDefault();
    }
  }

  protected discard(): void {
    const record = this.conflict.record();
    if (record) {
      this.conflict.reset(record);
      this.saved.set(null);
    }
  }

  protected onSubmit(event: Event): void {
    event.preventDefault();
    const record = this.conflict.record();
    if (!record) {
      return;
    }
    this.saved.set(null);
    void submit(this.settingsForm, async () => {
      this.conflict.clear();
      const current = this.conflict.record() ?? record;
      try {
        const response = await firstValueFrom(
          this.alerts.updateAlertSettings({ body: alertSettingsRequest(this.model(), current) }),
        );
        this.conflict.reset({ ...response, id: SETTINGS_ID });
        this.saved.set('Umbrales guardados. Aplican desde la siguiente revisión (hasta 30 s).');
        return undefined;
      } catch (error) {
        if (this.conflict.capture(error)) {
          return undefined;
        }
        return problemToFormErrors(error, this.settingsForm);
      }
    });
  }

  private fetchSettings() {
    return this.alerts
      .getAlertSettings()
      .pipe(map((settings): AlertSettingsRecord => ({ ...settings, id: SETTINGS_ID })));
  }
}
