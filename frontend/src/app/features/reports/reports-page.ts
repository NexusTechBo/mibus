import {
  ChangeDetectionStrategy,
  Component,
  computed,
  DestroyRef,
  inject,
  linkedSignal,
  signal,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { ReportsService } from '../../api/services/reports.service';
import { SessionStore } from '../../core/auth/session.store';
import { LineSelectionStore } from '../../core/lines/line-selection.store';
import { laPazToday } from '../../shared/format/date-time';
import { formatCount } from '../../shared/format/number';
import { FILE_SAVER } from '../../shared/files/file-saver';
import { isProblem } from '../../shared/forms/problem-details';
import { EmptyState } from '../../shared/ui/empty-state';
import { Icon } from '../../shared/ui/icon';
import { LaPazPipe } from '../../shared/format/format.pipes';
import {
  customRangeError,
  formatDayName,
  formatRange,
  MAX_REPORT_DAYS,
  presetRange,
  REPORT_PERIODS,
  ReportPeriodKey,
  ReportRange,
} from './report-periods';
import {
  alertBreakdown,
  contentDispositionFilename,
  dayBars,
  dayBarsDescription,
  defaultExportFilename,
  fleetBreakdown,
  formatMinutesValue,
  formatReportKm,
  formatServiceTime,
  hasOperation,
  headwayGroups,
  readBlobError,
  reportErrorMessage,
  totalAlerts,
} from './report-view';

export const REPORT_ROW_LIMIT = 50;
export const REPORT_CLOCK_MS = 60_000;

interface ReportParams extends ReportRange {
  lineId: string | undefined;
}

@Component({
  selector: 'app-reports-page',
  imports: [EmptyState, Icon, LaPazPipe],
  templateUrl: './reports-page.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReportsPage {
  private readonly reports = inject(ReportsService);
  private readonly session = inject(SessionStore);
  private readonly saveFile = inject(FILE_SAVER);
  protected readonly lines = inject(LineSelectionStore);

  protected readonly periods = REPORT_PERIODS;
  protected readonly maxDays = MAX_REPORT_DAYS;
  protected readonly formatCount = formatCount;
  protected readonly formatServiceTime = formatServiceTime;
  protected readonly formatKm = formatReportKm;
  protected readonly formatMinutes = formatMinutesValue;
  protected readonly formatDayName = formatDayName;

  private readonly clock = signal(Date.now());
  protected readonly today = computed(() =>
    laPazToday(this.clock() + this.session.serverClockOffsetMs()),
  );
  protected readonly period = signal<ReportPeriodKey>('thisWeek');
  protected readonly customFrom = signal('');
  protected readonly customTo = signal('');
  private readonly lineChoice = linkedSignal(() => this.lines.selectedLineId() ?? '');
  protected readonly lineFilter = computed(() => {
    const lineId = this.lineChoice();
    return lineId !== '' && this.lines.lines().some((line) => line.id === lineId) ? lineId : '';
  });
  protected readonly showAllBuses = signal(false);
  protected readonly showAllDrivers = signal(false);
  protected readonly exporting = signal(false);
  protected readonly exportError = signal<string | null>(null);
  protected readonly exportNotice = signal<string | null>(null);

  protected readonly range = computed<ReportRange>(() => {
    const period = this.period();
    return period === 'custom'
      ? { from: this.customFrom(), to: this.customTo() }
      : presetRange(period, this.today());
  });
  protected readonly rangeError = computed(() =>
    this.period() === 'custom' ? customRangeError(this.range(), this.today()) : null,
  );
  protected readonly rangeText = computed(() => formatRange(this.range()));
  protected readonly selectedLine = computed(
    () => this.lines.lines().find((line) => line.id === this.lineFilter()) ?? null,
  );
  protected readonly allLines = computed(() => this.lineFilter() === '');
  protected readonly scopeText = computed(() => {
    const line = this.selectedLine();
    return line ? `Línea ${line.code} · ${line.name}` : 'Todas las líneas';
  });

  private readonly params = computed<ReportParams | undefined>(
    () =>
      this.rangeError() === null && !this.lines.isLoading()
        ? { ...this.range(), lineId: this.lineFilter() || undefined }
        : undefined,
    { equal: sameParams },
  );
  protected readonly canExport = computed(() => this.params() !== undefined && !this.exporting());

  protected readonly reportResource = rxResource({
    params: () => this.params(),
    stream: ({ params }) => this.reports.getOperationsReport(params),
  });

  protected readonly report = computed(() =>
    this.reportResource.hasValue() ? this.reportResource.value() : null,
  );
  protected readonly errorMessage = computed(() => reportErrorMessage(this.reportResource.error()));
  protected readonly lineNotFound = computed(
    () => this.reportResource.status() === 'error' && isProblem(this.reportResource.error(), 404),
  );
  protected readonly liveText = computed(() => {
    if (this.reportResource.isLoading()) {
      return 'Calculando el reporte…';
    }
    return this.report() ? `Reporte actualizado: ${this.rangeText()}` : '';
  });
  protected readonly hasData = computed(() => {
    const report = this.report();
    return report !== null && hasOperation(report);
  });
  protected readonly alertsTotal = computed(() => {
    const report = this.report();
    return report ? totalAlerts(report.totals.alerts) : 0;
  });
  protected readonly fleetText = computed(() => {
    const totals = this.report()?.totals;
    return totals ? fleetBreakdown(totals.buses, totals.drivers) : '';
  });
  protected readonly alertsDetail = computed(() => {
    const report = this.report();
    return report ? alertBreakdown(report.totals.alerts) : '';
  });
  protected readonly bars = computed(() => dayBars(this.report()?.days ?? [], this.today()));
  protected readonly barsDescription = computed(() =>
    dayBarsDescription(this.report()?.days ?? []),
  );
  protected readonly barColumns = computed(
    () => `repeat(${Math.max(1, this.bars().length)}, minmax(0, 1fr))`,
  );
  protected readonly includesToday = computed(() => this.bars().some((bar) => bar.isToday));
  protected readonly headways = computed(() =>
    headwayGroups(this.report()?.headways ?? [], this.allLines()),
  );
  protected readonly visibleBuses = computed(() => {
    const buses = this.report()?.buses ?? [];
    return this.showAllBuses() ? buses : buses.slice(0, REPORT_ROW_LIMIT);
  });
  protected readonly visibleDrivers = computed(() => {
    const drivers = this.report()?.drivers ?? [];
    return this.showAllDrivers() ? drivers : drivers.slice(0, REPORT_ROW_LIMIT);
  });

  constructor() {
    const timer = setInterval(() => this.tick(), REPORT_CLOCK_MS);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected setPeriod(value: string): void {
    const key = REPORT_PERIODS.find((period) => period.key === value)?.key ?? 'thisWeek';
    this.tick();
    if (key === 'custom' && this.period() !== 'custom') {
      const current = this.range();
      this.customFrom.set(current.from);
      this.customTo.set(current.to);
    }
    this.period.set(key);
    this.resetView();
  }

  protected setCustomFrom(value: string): void {
    this.tick();
    this.customFrom.set(value);
    this.resetView();
  }

  protected setCustomTo(value: string): void {
    this.tick();
    this.customTo.set(value);
    this.resetView();
  }

  protected setLine(value: string): void {
    this.tick();
    this.lineChoice.set(value);
    this.resetView();
  }

  protected reload(): void {
    this.tick();
    this.reportResource.reload();
  }

  protected async exportExcel(): Promise<void> {
    const params = this.params();
    if (!params || this.exporting()) {
      return;
    }
    this.exporting.set(true);
    this.exportError.set(null);
    this.exportNotice.set(null);
    try {
      const response = await firstValueFrom(this.reports.exportOperationsReport$Response(params));
      const filename =
        contentDispositionFilename(response.headers.get('Content-Disposition')) ??
        defaultExportFilename(this.selectedLine()?.code ?? null, params.from, params.to);
      if (!response.body) {
        throw new Error('Respuesta vacía');
      }
      this.saveFile(response.body, filename);
      if (sameParams(params, this.params())) {
        this.exportNotice.set(`Se descargó ${filename}.`);
      }
    } catch (error) {
      const message = reportErrorMessage(await readBlobError(error));
      if (sameParams(params, this.params())) {
        this.exportError.set(`No se pudo exportar el reporte. ${message}`);
      }
    } finally {
      this.exporting.set(false);
    }
  }

  private resetView(): void {
    this.showAllBuses.set(false);
    this.showAllDrivers.set(false);
    this.exportError.set(null);
    this.exportNotice.set(null);
  }

  private tick(): void {
    this.clock.set(Date.now());
  }
}

function sameParams(a: ReportParams | undefined, b: ReportParams | undefined): boolean {
  return a === b || (!!a && !!b && a.from === b.from && a.to === b.to && a.lineId === b.lineId);
}
