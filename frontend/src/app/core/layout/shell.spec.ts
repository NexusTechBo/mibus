import { HttpTestingController } from '@angular/common/http/testing';
import { WritableSignal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { UserRole } from '../../api/models/user-role';
import { SessionStore } from '../auth/session.store';
import { providePanelTesting, settle, TEST_API } from '../../testing/panel-testing';
import { Shell } from './shell';

const SUMMARY_URL = `${TEST_API}/admin/alerts/summary`;

describe('Shell', () => {
  async function render(role: UserRole) {
    TestBed.configureTestingModule({ providers: providePanelTesting(role) });
    const fixture = TestBed.createComponent(Shell);
    await settle();
    return { fixture, http: TestBed.inject(HttpTestingController) };
  }

  function alertsLink(root: HTMLElement): HTMLAnchorElement | undefined {
    return [...root.querySelectorAll<HTMLAnchorElement>('nav[aria-label="Secciones"] a')].find(
      (link) => link.getAttribute('href') === '/alertas',
    );
  }

  it('muestra al operador el menú Alertas con las pendientes de atención', async () => {
    const { fixture, http } = await render('TenantOperator');
    const root = fixture.nativeElement as HTMLElement;
    http
      .expectOne(SUMMARY_URL)
      .flush({ open: 3, openUnacknowledged: 2, byType: { offRoute: 2, stopped: 1, noSignal: 0 } });
    await settle();

    const link = alertsLink(root)!;
    expect(link.querySelector('[data-testid="alertas-pendientes"]')?.textContent).toContain('2');
    expect(link.textContent?.replace(/\s+/g, ' ')).toContain('2 alertas sin atender');
    fixture.destroy();
    http.verify();
  });

  it('sin pendientes no muestra el contador', async () => {
    const { fixture, http } = await render('TenantAdmin');
    http
      .expectOne(SUMMARY_URL)
      .flush({ open: 1, openUnacknowledged: 0, byType: { offRoute: 1, stopped: 0, noSignal: 0 } });
    await settle();
    const link = alertsLink(fixture.nativeElement)!;
    expect(link.querySelector('[data-testid="alertas-pendientes"]')).toBeNull();
    fixture.destroy();
    http.verify();
  });

  it('el administrador de plataforma no consulta alertas', async () => {
    const { fixture, http } = await render('PlatformAdmin');
    expect(alertsLink(fixture.nativeElement)).toBeUndefined();
    http.expectNone(SUMMARY_URL);
    fixture.destroy();
  });

  it('al cambiar de central reinicia el contador y al cerrar sesión deja de consultar', async () => {
    const { fixture, http } = await render('TenantOperator');
    const root = fixture.nativeElement as HTMLElement;
    const session = TestBed.inject(SessionStore) as unknown as {
      tenant: WritableSignal<{ id: string; name: string; slug: string } | null>;
      isTenantStaff: WritableSignal<boolean>;
    };
    http
      .expectOne(SUMMARY_URL)
      .flush(
        { open: 2, openUnacknowledged: 2, byType: { offRoute: 2, stopped: 0, noSignal: 0 } },
        { headers: { ETag: 'W/"central-1"' } },
      );
    await settle();
    expect(root.querySelector('[data-testid="alertas-pendientes"]')).not.toBeNull();

    session.tenant.set({ id: 'central-2', name: 'Otra central', slug: 'otra-central' });
    await settle();
    expect(root.querySelector('[data-testid="alertas-pendientes"]')).toBeNull();
    const next = http.expectOne(SUMMARY_URL);
    expect(next.request.headers.has('If-None-Match')).toBe(false);
    next.flush({
      open: 0,
      openUnacknowledged: 0,
      byType: { offRoute: 0, stopped: 0, noSignal: 0 },
    });
    await settle();

    vi.useFakeTimers();
    try {
      session.isTenantStaff.set(false);
      await settle();
      vi.advanceTimersByTime(120_000);
      http.expectNone(SUMMARY_URL);
    } finally {
      vi.useRealTimers();
    }
    fixture.destroy();
    http.verify();
  });

  it('al destruirse deja de consultar el contador', async () => {
    vi.useFakeTimers();
    try {
      const { fixture, http } = await render('TenantAdmin');
      http.expectOne(SUMMARY_URL).flush({
        open: 0,
        openUnacknowledged: 0,
        byType: { offRoute: 0, stopped: 0, noSignal: 0 },
      });
      fixture.destroy();
      vi.advanceTimersByTime(120_000);
      http.expectNone(SUMMARY_URL);
      http.verify();
    } finally {
      vi.useRealTimers();
    }
  });
});
