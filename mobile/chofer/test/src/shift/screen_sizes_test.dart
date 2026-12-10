import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/app/routes.dart';
import 'package:mibus_chofer/src/device/device_checks.dart';
import 'package:mibus_chofer/src/history/history_screen.dart';
import 'package:mibus_chofer/src/shift/en_route_screen.dart';
import 'package:mibus_chofer/src/shift/start_shift_screen.dart';
import 'package:mibus_chofer/src/tracking/diagnostics_screen.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_chofer/src/tracking/tracking_controller.dart';
import 'package:mibus_core/api.dart';

import '../auth/fakes.dart';
import 'shift_harness.dart';

const Size _small = Size(360, 640);
const Size _large = Size(412, 892);

TrackingStatus _busyStatus() => TrackingStatus(
  state: TrackingState.offline,
  sessionId: 'session-1234567890',
  startedAt: shiftStartedAt,
  lastFixAt: fixedNow,
  lastAccuracyM: 12.4,
  lastConfirmedAt: fixedNow,
  pending: 1234,
  neighbors: BusNeighbors.fromJson(
    neighborsJson(
      ahead: neighborJson('108', 25),
      behind: neighborJson('112', 130),
    ),
  ),
  progress: BusProgress.fromJson(progressJson()),
  enqueued: 4321,
  confirmed: 3087,
  discardedInaccurate: 12,
  gpsRestarts: 2,
  lastError: 'HubException: la conexión se cerró sin respuesta del servidor',
  lastErrorAt: fixedNow,
);

void main() {
  late ShiftHarness harness;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
  });

  tearDown(() => harness.dispose());

  void expectAtLeast(
    WidgetTester tester,
    Finder finder,
    double minimum, {
    bool width = false,
  }) {
    expect(finder, findsWidgets, reason: '$finder');
    for (final element in finder.evaluate()) {
      final size = tester.getSize(find.byElementPredicate((e) => e == element));
      expect(size.height, greaterThanOrEqualTo(minimum), reason: '$finder');
      if (width) {
        expect(size.width, greaterThanOrEqualTo(minimum), reason: '$finder');
      }
    }
  }

  void worstCaseStartShift() {
    harness.backend
      ..driver = driverJson(licenseExpiresOn: '2026-12-20', expiringSoon: true)
      ..suggestedBus = busJson(internalNumber: '1027', inShift: true);
    harness.health.result = const ConnectionCheck(
      reachable: true,
      clockSkew: Duration(minutes: 5),
    );
    harness.battery.result = const BatteryCheck(level: 12, charging: false);
  }

  void worstCaseEnRoute() {
    harness.backend
      ..activeShift = shiftJson(
        internalNumber: '1027',
        startedAt: fixedNow.subtract(const Duration(hours: 11, minutes: 59)),
        trip: tripJson(sequence: 14),
        tripCount: 14,
        occupancy: occupancyJson('Seats', fixedNow),
        routeEnds: [
          {
            'direction': 'Outbound',
            'fromName': 'Terminal de Buses Avenida Ayacucho',
            'toName': 'Mercado La Cancha Avenida Esteban Arze',
          },
          {
            'direction': 'Inbound',
            'fromName': 'Mercado La Cancha Avenida Esteban Arze',
            'toName': 'Terminal de Buses Avenida Ayacucho',
          },
        ],
      )
      ..neighbors = neighborsJson(
        ahead: neighborJson('108', 25),
        behind: neighborJson('112', 130),
      )
      ..progress = progressJson();
    harness.bridge.running = false;
  }

  group('touch targets', () {
    for (final size in [_large, _small]) {
      testWidgets('Iniciar turno at ${size.width.toInt()} dp', (tester) async {
        worstCaseStartShift();
        await harness.pumpApp(tester, size: size);

        expectAtLeast(tester, byKey('open-history'), 64, width: true);
        expectAtLeast(tester, find.byTooltip('Más opciones'), 64, width: true);
        expectAtLeast(tester, byKey('change-bus'), 64);
        expectAtLeast(tester, byKey('direction-outbound'), 64);
        expectAtLeast(tester, byKey('direction-inbound'), 64);
        expectAtLeast(tester, byKey('start-shift'), 80);

        await tester.tap(find.byTooltip('Más opciones'));
        await tester.pumpAndSettle();
        expectAtLeast(
          tester,
          find.byWidgetPredicate((widget) => widget is PopupMenuItem),
          64,
        );
      });
    }

    testWidgets('Iniciar turno without bus', (tester) async {
      harness.backend.suggestedBus = null;
      await harness.pumpApp(tester);

      expectAtLeast(tester, byKey('choose-bus'), 64);
    });

    testWidgets('Iniciar turno banner actions', (tester) async {
      harness.backend.activeShift = shiftJson();
      await harness.pumpApp(tester);
      harness.backend.activeShift = null;
      harness.bridge.emit(const StoppedMessage(StopReason.shiftClosed));
      await tester.pumpAndSettle();
      expect(find.byType(StartShiftScreen), findsOneWidget);

      expectAtLeast(tester, byKey('shift-notice-dismiss'), 64);
    });

    for (final size in [_large, _small]) {
      testWidgets('En ruta at ${size.width.toInt()} dp', (tester) async {
        worstCaseEnRoute();
        await harness.pumpApp(tester, size: size);
        expect(find.byType(EnRouteScreen), findsOneWidget);

        expectAtLeast(tester, byKey('end-shift'), 64);
        for (final level in ['empty', 'seats', 'full']) {
          expectAtLeast(tester, byKey('occupancy-$level'), 72);
        }
        expectAtLeast(tester, byKey('switch-direction'), 68);
        expectAtLeast(tester, byKey('tracking-resumed-dismiss'), 64);

        await tapKey(tester, 'end-shift');
        expectAtLeast(tester, byKey('confirm-accept'), 64);
        expectAtLeast(tester, byKey('confirm-cancel'), 64);
      });
    }

    testWidgets('En ruta retry action', (tester) async {
      harness.backend.activeShift = shiftJson();
      harness.bridge
        ..running = false
        ..startError = Exception('servicio');
      await harness.pumpApp(tester);

      expectAtLeast(tester, byKey('tracking-retry'), 64);
    });
  });

  group('text scale 1.5 at 360×640 without overflow', () {
    testWidgets('Iniciar turno', (tester) async {
      worstCaseStartShift();
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          FakeReply.problem(422, 'no-published-route');
      await harness.pumpApp(tester, size: _small, textScale: 1.5);

      await tapKey(tester, 'start-shift');

      expect(byKey('license-expiring'), findsOneWidget);
      expect(byKey('clock-wrong'), findsOneWidget);
      expect(byKey('start-error'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    testWidgets('Iniciar turno with notice and missing permission', (
      tester,
    ) async {
      harness.backend.activeShift = shiftJson();
      harness.gateway.precise = false;
      await harness.pumpApp(tester, size: _small, textScale: 1.5);
      harness.backend.activeShift = null;
      harness.bridge.emit(const StoppedMessage(StopReason.shiftClosed));
      await tester.pumpAndSettle();

      expect(byKey('shift-notice'), findsOneWidget);
      expect(byKey('review-permissions'), findsOneWidget);
      expectAtLeast(tester, byKey('review-permissions'), 64);
      expect(tester.takeException(), isNull);
    });

    testWidgets('En ruta', (tester) async {
      worstCaseEnRoute();
      final container = await harness.pumpApp(
        tester,
        size: _small,
        textScale: 1.5,
      );
      harness.bridge.emit(StatusMessage(_busyStatus()));
      await tester.pumpAndSettle();

      expect(byKey('tracking-resumed'), findsOneWidget);
      expect(container.read(trackingControllerProvider).status, isNotNull);
      expect(tester.takeException(), isNull);
    });

    testWidgets('En ruta with error and stale occupancy', (tester) async {
      worstCaseEnRoute();
      harness.backend.activeShift = {
        ...harness.backend.activeShift!,
        'occupancy': occupancyJson(
          'Seats',
          fixedNow.subtract(const Duration(hours: 1)),
        ),
      };
      harness.bridge.startError = Exception('servicio');
      await harness.pumpApp(tester, size: _small, textScale: 1.5);

      expect(byKey('tracking-error'), findsOneWidget);
      expect(byKey('occupancy-hint'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });

    testWidgets('Mis turnos', (tester) async {
      harness.backend.history = (period, page, pageSize) => historyJson(
        period: period,
        shifts: 12,
        trips: 148,
        minutes: 6543,
        km: 1234.5,
        items: [
          for (var i = 0; i < 3; i++)
            summaryJson(
              id: 'shift-$i',
              internalNumber: '1027',
              startedAt: DateTime.utc(2026, 12, 3 - i, 11, 46),
              endedAt: DateTime.utc(2026, 12, 3 - i, 23, 59),
              trips: 14,
            ),
        ],
      );
      final container = await harness.pumpApp(
        tester,
        size: _small,
        textScale: 1.5,
      );
      await harness.open(tester, container, AppRoutes.history);

      expect(find.byType(HistoryScreen), findsOneWidget);
      await tester.scrollUntilVisible(byKey('past-shift-shift-2'), 300);
      await tester.pumpAndSettle();
      expect(tester.takeException(), isNull);
    });

    testWidgets('Diagnóstico', (tester) async {
      harness.backend.activeShift = shiftJson();
      harness.health.result = const ConnectionCheck(
        reachable: true,
        clockSkew: Duration(seconds: -125),
      );
      final container = await harness.pumpApp(
        tester,
        size: _small,
        textScale: 1.5,
      );
      harness.bridge.emit(StatusMessage(_busyStatus()));
      await tester.pumpAndSettle();
      await harness.open(tester, container, AppRoutes.diagnostics);

      expect(find.byType(DiagnosticsScreen), findsOneWidget);
      expect(find.text('-125 s · activa la hora automática'), findsOneWidget);
      await tester.scrollUntilVisible(
        byKey('diagnostics-refresh'),
        300,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.pumpAndSettle();
      expect(
        find.text('Sin señal · 1234 posiciones guardadas'),
        findsOneWidget,
      );
      expect(tester.takeException(), isNull);
    });

    testWidgets('Elegir bus', (tester) async {
      harness.backend.buses = [
        busJson(
          id: 'bus-9',
          internalNumber: '1027',
          plate: '4567ABCD',
          inShift: true,
        ),
      ];
      await harness.pumpApp(tester, size: _small, textScale: 1.5);

      await tapKey(tester, 'change-bus');

      expect(byKey('bus-option-bus-9'), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  });

  group('text scale 1.3 at 412×892 without overflow', () {
    testWidgets('Iniciar turno and En ruta', (tester) async {
      worstCaseStartShift();
      await harness.pumpApp(tester, textScale: 1.3);
      expect(tester.takeException(), isNull);

      await tapKey(tester, 'start-shift');

      expect(find.byType(EnRouteScreen), findsOneWidget);
      expect(tester.takeException(), isNull);
    });
  });
}
