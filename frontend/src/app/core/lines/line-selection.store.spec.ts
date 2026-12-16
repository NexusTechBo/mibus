import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ApplicationRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LineResponse } from '../../api/models/line-response';
import { me } from '../../testing/session-fixtures';
import { provideApiClient } from '../api/provide-api-client';
import { SessionStore } from '../auth/session.store';
import { API_BASE_URL } from '../config/api-base-url';
import { LINE_STORAGE_PREFIX, LineSelectionStore } from './line-selection.store';

const API = 'http://api.test';
const FAR_FUTURE = '2099-01-01T00:00:00Z';
const staff = me({ sessionExpiresAt: FAR_FUTURE });

function line(id: string, code: string): LineResponse {
  return {
    id,
    code,
    name: `Línea ${code}`,
    color: '#0E6B55',
    active: true,
    createdAt: '2026-01-01T00:00:00Z',
    updatedAt: '2026-01-01T00:00:00Z',
    version: 1,
  };
}

describe('LineSelectionStore', () => {
  let http: HttpTestingController;
  let session: SessionStore;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideApiClient(),
        { provide: API_BASE_URL, useValue: API },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    session = TestBed.inject(SessionStore);
  });

  afterEach(() => {
    http.verify();
    session.clear();
  });

  async function loadLines(lines: LineResponse[]): Promise<LineSelectionStore> {
    const store = TestBed.inject(LineSelectionStore);
    store.lines();
    TestBed.tick();
    const pageSize = 100;
    for (let page = 1; (page - 1) * pageSize < Math.max(lines.length, 1); page++) {
      const request = http.expectOne((r) => r.url === `${API}/admin/lines`);
      expect(request.request.params.get('active')).toBe('true');
      expect(request.request.params.get('page')).toBe(String(page));
      expect(request.request.params.get('pageSize')).toBe(String(pageSize));
      request.flush({
        items: lines.slice((page - 1) * pageSize, page * pageSize),
        page,
        pageSize,
        total: lines.length,
      });
    }
    await TestBed.inject(ApplicationRef).whenStable();
    return store;
  }

  it('elige la primera línea por código si no hay una guardada', async () => {
    session.start(staff);
    const store = await loadLines([line('l2', '205'), line('l1', '105')]);

    expect(store.lines().map((l) => l.code)).toEqual(['105', '205']);
    expect(store.selectedLineId()).toBe('l1');
  });

  it('trae todas las páginas de líneas, no solo las primeras 100', async () => {
    session.start(staff);
    const many = Array.from({ length: 150 }, (_, index) =>
      line(`l${index}`, String(index + 100).padStart(3, '0')),
    );
    const store = await loadLines(many.reverse());

    expect(store.lines()).toHaveLength(150);
    expect(store.lines()[0].code).toBe('100');
    expect(store.lines()[149].code).toBe('249');
  });

  it('recuerda la línea elegida por central en localStorage', async () => {
    localStorage.setItem(`${LINE_STORAGE_PREFIX}t1`, 'l2');
    session.start(staff);
    const store = await loadLines([line('l1', '105'), line('l2', '205')]);
    expect(store.selectedLine()?.code).toBe('205');

    store.select('l1');
    expect(store.selectedLineId()).toBe('l1');
    expect(localStorage.getItem(`${LINE_STORAGE_PREFIX}t1`)).toBe('l1');

    store.select('de-otra-central');
    expect(store.selectedLineId()).toBe('l1');
  });

  it('ignora una línea guardada que ya no existe', async () => {
    localStorage.setItem(`${LINE_STORAGE_PREFIX}t1`, 'borrada');
    session.start(staff);
    const store = await loadLines([line('l1', '105')]);
    expect(store.selectedLineId()).toBe('l1');
  });

  it('no pide líneas para el PlatformAdmin', async () => {
    session.start(me({ role: 'PlatformAdmin', tenant: null, sessionExpiresAt: FAR_FUTURE }));
    const store = TestBed.inject(LineSelectionStore);
    store.lines();
    TestBed.tick();
    http.expectNone((r) => r.url === `${API}/admin/lines`);
    expect(store.selectedLine()).toBeNull();
  });
});
