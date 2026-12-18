import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { EnvironmentProviders, Provider, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AlertResponse } from '../api/models/alert-response';
import { BusResponse } from '../api/models/bus-response';
import { DriverDetailResponse } from '../api/models/driver-detail-response';
import { DriverResponse } from '../api/models/driver-response';
import { FareRuleResponse } from '../api/models/fare-rule-response';
import { FareTableResponse } from '../api/models/fare-table-response';
import { FareTableSummaryResponse } from '../api/models/fare-table-summary-response';
import { LineResponse } from '../api/models/line-response';
import { PagedResultOfBusResponse } from '../api/models/paged-result-of-bus-response';
import { RouteResponse } from '../api/models/route-response';
import { RouteSummaryResponse } from '../api/models/route-summary-response';
import { ShiftDetailResponse } from '../api/models/shift-detail-response';
import { ShiftSummaryResponse } from '../api/models/shift-summary-response';
import { ShiftTrackResponse } from '../api/models/shift-track-response';
import { ShiftTripResponse } from '../api/models/shift-trip-response';
import { OperationsReportResponse } from '../api/models/operations-report-response';
import { TodayReportResponse } from '../api/models/today-report-response';
import { UserRole } from '../api/models/user-role';
import { ZoneResponse } from '../api/models/zone-response';
import { conditionalRequestInterceptor } from '../core/api/conditional-request';
import { provideApiClient } from '../core/api/provide-api-client';
import { SessionStore } from '../core/auth/session.store';
import { API_BASE_URL } from '../core/config/api-base-url';
import { LineSelectionStore } from '../core/lines/line-selection.store';
import { MAP_ADAPTER_FACTORY } from '../shared/map/map-adapter';
import { SEARCH_DEBOUNCE_MS } from '../shared/ui/debounced';
import { FakeMapAdapter } from './fake-map-adapter';

export const TEST_API = 'http://api.test';

export const LINE_105 = {
  id: 'linea-105',
  code: '105',
  name: 'Sindicato Central',
  active: true,
} as LineResponse;

export const LINE_210 = {
  id: 'linea-210',
  code: '210',
  name: 'Cooperativa Norte',
  active: true,
} as LineResponse;

export const TENANT = { id: 't1', name: 'Central de prueba', slug: 'central-prueba' };

export const SESSION_USER = {
  id: 'u1',
  email: 'admin@central.bo',
  fullName: 'Ana Rojas',
};

export function providePanelTesting(
  role: UserRole = 'TenantAdmin',
  selectedLine: LineResponse | null = LINE_105,
  adapter: FakeMapAdapter = new FakeMapAdapter(),
): (Provider | EnvironmentProviders)[] {
  return [
    provideRouter([]),
    provideHttpClient(withInterceptors([conditionalRequestInterceptor])),
    provideHttpClientTesting(),
    provideApiClient(),
    { provide: API_BASE_URL, useValue: TEST_API },
    {
      provide: SessionStore,
      useValue: {
        role: signal(role),
        user: signal({ ...SESSION_USER, role, tenant: role === 'PlatformAdmin' ? null : TENANT }),
        tenant: signal(role === 'PlatformAdmin' ? null : TENANT),
        isTenantStaff: signal(role !== 'PlatformAdmin'),
        isAuthenticated: signal(true),
        serverClockOffsetMs: signal(0),
        renewalIssue: signal(null),
        reloadProfile: () => Promise.resolve(),
      },
    },
    { provide: MAP_ADAPTER_FACTORY, useValue: () => Promise.resolve(adapter) },
    { provide: LineSelectionStore, useValue: fakeLineSelection(selectedLine) },
  ];
}

export function fakeLineSelection(selectedLine: LineResponse | null) {
  const lines = signal([LINE_105, LINE_210]);
  const selectedLineId = signal(selectedLine?.id ?? null);
  const selected = signal(selectedLine);
  return {
    lines,
    isLoading: signal(false),
    hasError: signal(false),
    selectedLineId,
    selectedLine: selected,
    select: (lineId: string) => {
      const line = lines().find((item) => item.id === lineId);
      if (line) {
        selectedLineId.set(line.id);
        selected.set(line);
      }
    },
    reload: () => undefined,
  };
}

export async function settle(rounds = 4): Promise<void> {
  for (let i = 0; i < rounds; i++) {
    await Promise.resolve();
    TestBed.tick();
  }
}

export async function afterSearchDebounce(): Promise<void> {
  TestBed.tick();
  await new Promise((resolve) => setTimeout(resolve, SEARCH_DEBOUNCE_MS + 50));
  await settle();
}

export function bodyText(): string {
  return document.body.textContent?.replace(/\s+/g, ' ') ?? '';
}

export function findButton(text: string, root: ParentNode = document.body): HTMLButtonElement {
  const button = [...root.querySelectorAll('button')].find(
    (item) => item.textContent?.replace(/\s+/g, ' ').trim() === text,
  );
  if (!button) {
    throw new Error(`No se encontró el botón "${text}"`);
  }
  return button;
}

export function queryButton(text: string, root: ParentNode = document.body) {
  return (
    [...root.querySelectorAll('button')].find(
      (item) => item.textContent?.replace(/\s+/g, ' ').trim() === text,
    ) ?? null
  );
}

export function dialogElement(): HTMLElement | null {
  return document.querySelector<HTMLElement>('[role="dialog"]');
}

export function inputByLabel(label: string, root: ParentNode = document.body): HTMLInputElement {
  const labels = [...root.querySelectorAll('label')].map((item) => ({
    item,
    text: item.textContent?.replace(/\s+/g, ' ').trim() ?? '',
  }));
  const element = (
    labels.find(({ text }) => text === label) ?? labels.find(({ text }) => text.startsWith(label))
  )?.item;
  const control =
    (element?.htmlFor ? document.getElementById(element.htmlFor) : null) ??
    element?.querySelector('input, select, textarea');
  if (!control) {
    throw new Error(`No se encontró el campo "${label}"`);
  }
  return control as HTMLInputElement;
}

export function typeInto(control: HTMLInputElement | HTMLSelectElement, value: string): void {
  control.value = value;
  control.dispatchEvent(new Event('input', { bubbles: true }));
  control.dispatchEvent(new Event('change', { bubbles: true }));
}

export function page<T>(items: T[], total = items.length, pageNumber = 1, pageSize = 20) {
  return { items, total, page: pageNumber, pageSize };
}

export function busResponse(overrides: Partial<BusResponse> = {}): BusResponse {
  return {
    id: 'bus-12',
    lineId: LINE_105.id,
    lineCode: '105',
    ownerId: 'prop-1',
    ownerName: 'Luis Flores',
    plate: '1893HKL',
    internalNumber: '12',
    vehicleType: 'Micro',
    capacity: 30,
    status: 'Active',
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    activeShift: null,
    version: 1,
    ...overrides,
  };
}

export function busPage(items: BusResponse[]): PagedResultOfBusResponse {
  return page(items);
}

export function driverResponse(overrides: Partial<DriverResponse> = {}): DriverResponse {
  return {
    id: 'chofer-1',
    fullName: 'Carlos Mamani Quispe',
    ci: '7000001',
    phone: '70000001',
    licenseNumber: 'L-1',
    licenseCategory: 'B',
    licenseExpiresOn: '2028-01-01',
    status: 'Active',
    hasDevice: true,
    lastLoginAt: null,
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 1,
    ...overrides,
  };
}

export function driverDetail(overrides: Partial<DriverDetailResponse> = {}): DriverDetailResponse {
  return {
    id: 'chofer-1',
    fullName: 'Carlos Mamani Quispe',
    ci: '7000001',
    phone: '70000001',
    licenseNumber: 'L-1',
    licenseCategory: 'B',
    licenseExpiresOn: '2028-01-01',
    status: 'Active',
    device: { model: 'Pixel 8', boundAt: '2026-12-02T14:00:00Z' },
    lastLoginAt: '2026-12-10T14:00:00Z',
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 1,
    ...overrides,
  };
}

export function shiftSummary(overrides: Partial<ShiftSummaryResponse> = {}): ShiftSummaryResponse {
  return {
    id: 'turno-1',
    bus: { id: 'bus-12', internalNumber: '12', plate: '1893HKL' },
    driver: { id: 'chofer-1', fullName: 'Carlos Mamani Quispe' },
    line: { id: LINE_105.id, code: '105', name: 'Sindicato Central' },
    startedAt: '2026-12-15T12:00:00Z',
    endedAt: null,
    status: 'Active',
    tripCount: 2,
    currentDirection: 'Inbound',
    ...overrides,
  };
}

export function shiftDetailResponse(
  overrides: Partial<ShiftDetailResponse> = {},
): ShiftDetailResponse {
  return {
    id: 'turno-1',
    bus: { id: 'bus-12', internalNumber: '12', plate: '1893HKL' },
    driver: { id: 'chofer-1', fullName: 'Carlos Mamani Quispe' },
    line: { id: LINE_105.id, code: '105', name: 'Sindicato Central' },
    startedAt: '2026-12-15T12:00:00Z',
    endedAt: null,
    status: 'Active',
    startedByUserId: null,
    closedByUserId: null,
    closeNote: null,
    trips: [
      tripResponse(),
      tripResponse({
        id: 'vuelta-2',
        sequence: 2,
        direction: 'Inbound',
        routeId: 'ruta-vuelta',
        startedAt: '2026-12-15T13:10:00Z',
        endedAt: null,
        distanceM: null,
      }),
    ],
    ...overrides,
  };
}

export function tripResponse(overrides: Partial<ShiftTripResponse> = {}): ShiftTripResponse {
  return {
    id: 'vuelta-1',
    sequence: 1,
    direction: 'Outbound',
    routeId: 'ruta-ida',
    startedAt: '2026-12-15T12:00:00Z',
    endedAt: '2026-12-15T13:10:00Z',
    distanceM: 12345,
    ...overrides,
  };
}

export function shiftTrack(overrides: Partial<ShiftTrackResponse> = {}): ShiftTrackResponse {
  return {
    shiftId: 'turno-1',
    tripId: null,
    from: '2026-12-15T12:00:00Z',
    to: '2026-12-15T14:00:00Z',
    pointCount: 3,
    geometry: {
      type: 'LineString',
      coordinates: [
        [-66.15, -17.39],
        [-66.16, -17.4],
      ],
    },
    ...overrides,
  };
}

export function pressEscape(): void {
  document.body.dispatchEvent(
    new KeyboardEvent('keydown', { key: 'Escape', keyCode: 27, bubbles: true, cancelable: true }),
  );
}

export function clickBackdrop(): void {
  (document.querySelector('.cdk-overlay-backdrop') as HTMLElement | null)?.click();
}

export const ZONE_CBBA = { id: 'zona-cbba', name: 'Cochabamba' };
export const ZONE_QUILLA = { id: 'zona-quilla', name: 'Quillacollo' };
export const ZONE_SACABA = { id: 'zona-sacaba', name: 'Sacaba' };

export function zoneResponse(zone: { id: string; name: string }): ZoneResponse {
  return {
    ...zone,
    areaM2: 1_000_000,
    status: 'Active',
    geometry: { type: 'Polygon', coordinates: [] },
    createdAt: '2026-12-01T14:00:00Z',
    updatedAt: '2026-12-01T14:00:00Z',
    version: 1,
  };
}

export function fareRule(
  origin: { id: string; name: string },
  destination: { id: string; name: string },
  category: FareRuleResponse['category'],
  amountCents: number | null,
): FareRuleResponse {
  return {
    originZoneId: origin.id,
    originZoneName: origin.name,
    destinationZoneId: destination.id,
    destinationZoneName: destination.name,
    category,
    amountCents,
  };
}

export function fareTable(overrides: Partial<FareTableResponse> = {}): FareTableResponse {
  return {
    id: 'tarifa-3',
    lineId: LINE_105.id,
    lineCode: '105',
    version: 3,
    status: 'Draft',
    state: 'Draft',
    effectiveFrom: null,
    effectiveUntil: null,
    categories: [
      { category: 'General', calculation: 'FixedAmount', discountPercent: null },
      { category: 'Student', calculation: 'FixedAmount', discountPercent: null },
      { category: 'Senior', calculation: 'DiscountPercent', discountPercent: 50 },
    ],
    rules: [
      fareRule(ZONE_CBBA, ZONE_CBBA, 'General', 300),
      fareRule(ZONE_CBBA, ZONE_CBBA, 'Student', 200),
      fareRule(ZONE_CBBA, ZONE_QUILLA, 'General', 400),
      fareRule(ZONE_CBBA, ZONE_QUILLA, 'Student', null),
      fareRule(ZONE_QUILLA, ZONE_QUILLA, 'General', 290),
      fareRule(ZONE_QUILLA, ZONE_QUILLA, 'Student', 150),
    ],
    warnings: [],
    publishedBy: null,
    publishedByName: null,
    publishedAt: null,
    createdAt: '2026-12-10T14:00:00Z',
    updatedAt: '2026-12-10T14:00:00Z',
    rowVersion: 11,
    ...overrides,
  };
}

export function fareSummary(
  overrides: Partial<FareTableSummaryResponse> = {},
): FareTableSummaryResponse {
  return {
    id: 'tarifa-3',
    lineId: LINE_105.id,
    lineCode: '105',
    version: 3,
    status: 'Draft',
    state: 'Draft',
    effectiveFrom: null,
    effectiveUntil: null,
    segmentCount: 3,
    publishedByName: null,
    publishedAt: null,
    createdAt: '2026-12-10T14:00:00Z',
    updatedAt: '2026-12-10T14:00:00Z',
    ...overrides,
  };
}

export const ROUTE_LINE: [number, number][] = [
  [-66.17, -17.39],
  [-66.165, -17.39],
  [-66.16, -17.39],
  [-66.155, -17.39],
];

export function routeResponse(overrides: Partial<RouteResponse> = {}): RouteResponse {
  return {
    id: 'ruta-ida-2',
    lineId: LINE_105.id,
    lineCode: '105',
    direction: 'Outbound',
    version: 2,
    status: 'Draft',
    geometry: { type: 'LineString', coordinates: ROUTE_LINE.map(([lng, lat]) => [lng, lat]) },
    lengthM: 1590,
    landmarks: [
      {
        id: 'punto-1',
        name: 'Plaza Colón',
        point: { type: 'Point', coordinates: [-66.168, -17.3901] },
        progressM: 210,
      },
      {
        id: 'punto-2',
        name: 'La Cancha',
        point: { type: 'Point', coordinates: [-66.158, -17.3899] },
        progressM: 1270,
      },
    ],
    warnings: [],
    publishedAt: null,
    publishedBy: null,
    publishedByName: null,
    createdAt: '2026-12-10T14:00:00Z',
    updatedAt: '2026-12-10T14:00:00Z',
    rowVersion: 31,
    ...overrides,
  };
}

export function routeSummary(overrides: Partial<RouteSummaryResponse> = {}): RouteSummaryResponse {
  return {
    id: 'ruta-ida-2',
    lineId: LINE_105.id,
    lineCode: '105',
    direction: 'Outbound',
    version: 2,
    status: 'Draft',
    lengthM: 1590,
    landmarkCount: 2,
    publishedAt: null,
    publishedByName: null,
    createdAt: '2026-12-10T14:00:00Z',
    updatedAt: '2026-12-10T14:00:00Z',
    ...overrides,
  };
}

export function alertResponse(overrides: Partial<AlertResponse> = {}): AlertResponse {
  return {
    id: 'alerta-1',
    type: 'OffRoute',
    status: 'Open',
    lineId: LINE_105.id,
    lineCode: '105',
    busId: 'bus-27',
    internalNumber: '27',
    plate: '2001ABC',
    shiftId: 'turno-27',
    tripId: 'vuelta-27',
    direction: 'Outbound',
    driver: { id: 'chofer-27', fullName: 'Juana Vargas' },
    startedAt: '2026-12-15T13:54:00Z',
    openedAt: '2026-12-15T13:57:00Z',
    closedAt: null,
    closeReason: null,
    peakOffRouteM: 1150,
    landmarkName: null,
    lat: -17.39,
    lng: -66.15,
    acknowledgedAt: null,
    acknowledgedByName: null,
    note: null,
    ...overrides,
  };
}

export function todayReport(overrides: Partial<TodayReportResponse> = {}): TodayReportResponse {
  return {
    date: '2026-12-15',
    completedTrips: 57,
    incompleteTrips: 2,
    pendingTrips: 14,
    byBus: [{ busId: 'bus-12', completedTrips: 4, incompleteTrips: 1, pendingTrips: 1 }],
    ...overrides,
  };
}

export function operationsReport(
  overrides: Partial<OperationsReportResponse> = {},
): OperationsReportResponse {
  return {
    from: '2026-12-14',
    to: '2026-12-18',
    lineId: LINE_105.id,
    lineCode: '105',
    generatedAt: '2026-12-18T14:00:00Z',
    totals: {
      completedTrips: 612,
      incompleteTrips: 9,
      unmeasuredTrips: 0,
      serviceMinutes: 41_040,
      distanceKm: 8123.4,
      shifts: 120,
      buses: 18,
      drivers: 21,
      avgTripMinutes: { outbound: 52.3, inbound: 49 },
      medianHeadwayMinutes: 7.4,
      alerts: { offRoute: 12, stopped: 8, noSignal: 3 },
    },
    days: [
      {
        date: '2026-12-14',
        completedTrips: 94,
        incompleteTrips: 1,
        serviceMinutes: 6000,
        distanceKm: 1200,
        alerts: 4,
      },
      {
        date: '2026-12-15',
        completedTrips: 91,
        incompleteTrips: 2,
        serviceMinutes: 5900,
        distanceKm: 1180,
        alerts: 3,
      },
      {
        date: '2026-12-16',
        completedTrips: 96,
        incompleteTrips: 0,
        serviceMinutes: 6100,
        distanceKm: 1220,
        alerts: 5,
      },
      {
        date: '2026-12-17',
        completedTrips: 99,
        incompleteTrips: 3,
        serviceMinutes: 6200,
        distanceKm: 1250,
        alerts: 6,
      },
      {
        date: '2026-12-18',
        completedTrips: 57,
        incompleteTrips: 3,
        serviceMinutes: 3500,
        distanceKm: 700,
        alerts: 5,
      },
    ],
    headways: [
      {
        lineId: LINE_105.id,
        lineCode: '105',
        direction: 'Outbound',
        band: {
          key: '06-09',
          label: 'Pico de la mañana (06:00–09:00)',
          fromLocal: '06:00',
          toLocal: '09:00',
        },
        medianMinutes: 5.8,
        samples: 40,
      },
      {
        lineId: LINE_105.id,
        lineCode: '105',
        direction: 'Outbound',
        band: {
          key: '17-21',
          label: 'Pico de la tarde (17:00–21:00)',
          fromLocal: '17:00',
          toLocal: '21:00',
        },
        medianMinutes: 9.6,
        samples: 31,
      },
    ],
    buses: [
      {
        busId: 'bus-08',
        internalNumber: '08',
        plate: '1234ABC',
        lineCode: '105',
        drivers: ['Rosa Quispe'],
        completedTrips: 41,
        incompleteTrips: 0,
        serviceMinutes: 2760,
        distanceKm: 598,
        alerts: 0,
      },
      {
        busId: 'bus-22',
        internalNumber: '22',
        plate: '4321CBA',
        lineCode: '105',
        drivers: ['Pablo Gutiérrez', 'Hugo Torrico'],
        completedTrips: 31,
        incompleteTrips: 2,
        serviceMinutes: 2400,
        distanceKm: 462.5,
        alerts: 6,
      },
    ],
    drivers: [
      {
        driverId: 'chofer-1',
        fullName: 'Pablo Gutiérrez',
        buses: ['22'],
        shifts: 5,
        completedTrips: 20,
        incompleteTrips: 1,
        serviceMinutes: 1500,
        distanceKm: 300,
        alerts: 4,
      },
    ],
    ...overrides,
  };
}
