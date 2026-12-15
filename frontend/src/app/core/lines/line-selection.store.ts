import { computed, inject, Injectable, linkedSignal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { EMPTY, expand, map, reduce } from 'rxjs';
import { LineResponse } from '../../api/models/line-response';
import { LinesService } from '../../api/services/lines.service';
import { SessionStore } from '../auth/session.store';

export const LINE_STORAGE_PREFIX = 'mibus.panel.linea.';
const PAGE_SIZE = 100;

function readStoredLine(tenantId: string): string | null {
  try {
    return localStorage.getItem(`${LINE_STORAGE_PREFIX}${tenantId}`);
  } catch {
    return null;
  }
}

function storeLine(tenantId: string, lineId: string): void {
  try {
    localStorage.setItem(`${LINE_STORAGE_PREFIX}${tenantId}`, lineId);
  } catch {
    return;
  }
}

@Injectable({ providedIn: 'root' })
export class LineSelectionStore {
  private readonly session = inject(SessionStore);
  private readonly linesService = inject(LinesService);

  private readonly tenantId = computed(() =>
    this.session.isTenantStaff() ? (this.session.tenant()?.id ?? undefined) : undefined,
  );

  private readonly linesResource = rxResource({
    params: () => this.tenantId(),
    stream: () => this.fetchAllLines(),
    defaultValue: [] as LineResponse[],
  });

  readonly lines = computed(() =>
    this.linesResource.hasValue() ? this.linesResource.value() : [],
  );
  readonly isLoading = this.linesResource.isLoading;
  readonly hasError = computed(() => this.linesResource.status() === 'error');

  private readonly selectedId = linkedSignal<LineResponse[], string | null>({
    source: this.lines,
    computation: (lines) => {
      const tenantId = this.tenantId();
      const stored = tenantId ? readStoredLine(tenantId) : null;
      return lines.find((line) => line.id === stored)?.id ?? lines[0]?.id ?? null;
    },
  });

  readonly selectedLineId = this.selectedId.asReadonly();
  readonly selectedLine = computed(
    () => this.lines().find((line) => line.id === this.selectedId()) ?? null,
  );

  private fetchAllLines() {
    const fetchPage = (page: number) =>
      this.linesService.listLines({ active: true, page, pageSize: PAGE_SIZE });
    return fetchPage(1).pipe(
      expand((result) =>
        result.page * result.pageSize < result.total && result.items.length > 0
          ? fetchPage(result.page + 1)
          : EMPTY,
      ),
      reduce((lines, result) => [...lines, ...result.items], [] as LineResponse[]),
      map((lines) => lines.sort((a, b) => a.code.localeCompare(b.code, 'es'))),
    );
  }

  select(lineId: string): void {
    const tenantId = this.tenantId();
    if (!tenantId || !this.lines().some((line) => line.id === lineId)) {
      return;
    }
    this.selectedId.set(lineId);
    storeLine(tenantId, lineId);
  }

  reload(): void {
    this.linesResource.reload();
  }
}
