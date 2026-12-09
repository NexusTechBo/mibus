import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/device/device_checks.dart';
import 'package:mibus_chofer/src/permissions/permission_gateway.dart';
import 'package:mibus_chofer/src/shift/en_route_screen.dart';
import 'package:mibus_chofer/src/shift/shift_messages.dart';
import 'package:mibus_chofer/src/shift/start_shift_screen.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';

import '../auth/fakes.dart';
import 'shift_harness.dart';

void main() {
  late ShiftHarness harness;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
  });

  tearDown(() => harness.dispose());

  FilledButton startButton(WidgetTester tester) => tester.widget<FilledButton>(
    find.descendant(
      of: byKey('start-shift'),
      matching: find.byType(FilledButton),
    ),
  );

  Future<void> start(WidgetTester tester) => tapKey(tester, 'start-shift');

  testWidgets('shows the line, the greeting, the bus and both directions', (
    tester,
  ) async {
    await harness.pumpApp(tester);

    expect(find.byType(StartShiftScreen), findsOneWidget);
    expect(find.text('Línea 105 · Central de prueba'), findsOneWidget);
    expect(find.text('Hola, Carlos'), findsOneWidget);
    expect(find.text('Bus asignado hoy'), findsOneWidget);
    expect(find.text('Interno 12'), findsOneWidget);
    expect(find.text('Placa 9001XYZ'), findsOneWidget);
    expect(find.text('En turno'), findsNothing);
    expect(textIn('direction-outbound', 'Ida'), findsOneWidget);
    expect(textIn('direction-outbound', 'a La Cancha'), findsOneWidget);
    expect(textIn('direction-inbound', 'Vuelta'), findsOneWidget);
    expect(textIn('direction-inbound', 'a Cala Cala'), findsOneWidget);
    expect(startButton(tester).onPressed, isNotNull);
  });

  testWidgets('a suggested bus that is in shift shows the En turno badge', (
    tester,
  ) async {
    harness.backend.suggestedBus = busJson(inShift: true);

    await harness.pumpApp(tester);

    expect(find.text('En turno'), findsOneWidget);
  });

  testWidgets('without a suggested bus it asks to choose one', (tester) async {
    harness.backend.suggestedBus = null;

    await harness.pumpApp(tester);

    expect(find.text('Sin bus asignado'), findsOneWidget);
    expect(byKey('choose-bus'), findsOneWidget);
    expect(startButton(tester).onPressed, isNull);
  });

  group('checks', () {
    testWidgets('all green', (tester) async {
      await harness.pumpApp(tester);

      expect(textIn('check-gps', 'Ubicación (GPS)'), findsOneWidget);
      expect(textIn('check-gps', 'Activa'), findsOneWidget);
      expect(textIn('check-connection', 'Conectado'), findsOneWidget);
      expect(textIn('check-battery', '80 %'), findsOneWidget);
      expect(byKey('check-clock'), findsNothing);
      expect(byKey('clock-wrong'), findsNothing);
    });

    testWidgets('while they run they say Revisando…', (tester) async {
      harness.health.gate = Completer();

      await harness.pumpApp(tester, settle: false);

      expect(textIn('check-connection', 'Revisando…'), findsOneWidget);

      harness.health.gate!.complete(
        const ConnectionCheck(reachable: true, clockSkew: Duration.zero),
      );
      await tester.pumpAndSettle();

      expect(textIn('check-connection', 'Conectado'), findsOneWidget);
    });

    testWidgets('GPS without permission', (tester) async {
      harness.gateway.access = LocationAccess.denied;

      await harness.pumpApp(tester);

      expect(textIn('check-gps', 'Sin permiso'), findsOneWidget);
      expect(
        find.text('MiBus necesita permiso de ubicación para iniciar.'),
        findsOneWidget,
      );
    });

    testWidgets('GPS turned off', (tester) async {
      harness.gateway.serviceEnabled = false;

      await harness.pumpApp(tester);

      expect(textIn('check-gps', 'Apagada'), findsOneWidget);
    });

    testWidgets('MiBus unreachable', (tester) async {
      harness.health.result = const ConnectionCheck(reachable: false);

      await harness.pumpApp(tester);

      expect(textIn('check-connection', 'Sin conexión'), findsOneWidget);
    });

    testWidgets('a failing health probe counts as no connection', (
      tester,
    ) async {
      harness.health.error = Exception('boom');

      await harness.pumpApp(tester);

      expect(textIn('check-connection', 'Sin conexión'), findsOneWidget);
    });

    testWidgets('low battery without charger warns but does not block', (
      tester,
    ) async {
      harness.battery.result = const BatteryCheck(level: 29, charging: false);

      await harness.pumpApp(tester);

      expect(
        textIn('check-battery', '29 % · conecta el cargador'),
        findsOneWidget,
      );
      expect(startButton(tester).onPressed, isNotNull);
    });

    testWidgets('low battery while charging is fine', (tester) async {
      harness.battery.result = const BatteryCheck(level: 15, charging: true);

      await harness.pumpApp(tester);

      expect(textIn('check-battery', '15 % · cargando'), findsOneWidget);
    });

    testWidgets('30 % without charger is not low', (tester) async {
      harness.battery.result = const BatteryCheck(level: 30, charging: false);

      await harness.pumpApp(tester);

      expect(textIn('check-battery', '30 %'), findsOneWidget);
    });

    testWidgets('unknown battery says Sin dato', (tester) async {
      harness.battery.result = null;

      await harness.pumpApp(tester);

      expect(textIn('check-battery', 'Sin dato'), findsOneWidget);
    });

    testWidgets('a wrong clock shows the row and the banner without blocking', (
      tester,
    ) async {
      harness.health.result = const ConnectionCheck(
        reachable: true,
        clockSkew: Duration(minutes: 3),
      );

      await harness.pumpApp(tester);

      expect(textIn('check-clock', 'Hora del celular'), findsOneWidget);
      expect(textIn('check-clock', 'Incorrecta'), findsOneWidget);
      expect(
        find.text(
          'La hora del celular no es correcta. Activa la hora automática.',
        ),
        findsOneWidget,
      );
      expect(startButton(tester).onPressed, isNotNull);
    });

    testWidgets('a clock behind by more than a minute is also wrong', (
      tester,
    ) async {
      harness.health.result = const ConnectionCheck(
        reachable: true,
        clockSkew: Duration(seconds: -61),
      );

      await harness.pumpApp(tester);

      expect(byKey('check-clock'), findsOneWidget);
    });

    testWidgets('a clock within a minute is not shown', (tester) async {
      harness.health.result = const ConnectionCheck(
        reachable: true,
        clockSkew: Duration(seconds: 60),
      );

      await harness.pumpApp(tester);

      expect(byKey('check-clock'), findsNothing);
      expect(byKey('clock-wrong'), findsNothing);
    });
  });

  group('license', () {
    testWidgets('expiring soon shows an amber warning and allows starting', (
      tester,
    ) async {
      harness.backend.driver = driverJson(
        licenseExpiresOn: '2026-12-20',
        expiringSoon: true,
      );

      await harness.pumpApp(tester);

      expect(
        textIn(
          'license-expiring',
          'Tu licencia vence el 20/12/2026. Renuévala a tiempo.',
        ),
        findsOneWidget,
      );
      expect(byKey('license-expired'), findsNothing);
      expect(startButton(tester).onPressed, isNotNull);
    });

    testWidgets('expired blocks starting', (tester) async {
      harness.backend.driver = driverJson(
        licenseExpiresOn: '2026-11-30',
        expiringSoon: true,
        expired: true,
      );

      await harness.pumpApp(tester);

      expect(
        textIn(
          'license-expired',
          'Tu licencia venció el 30/11/2026. No puedes iniciar turno: habla '
              'con la central.',
        ),
        findsOneWidget,
      );
      expect(byKey('license-expiring'), findsNothing);
      expect(startButton(tester).onPressed, isNull);
    });
  });

  group('starting', () {
    testWidgets('goes to En ruta before the service finishes starting', (
      tester,
    ) async {
      harness.bridge.running = false;
      await harness.pumpApp(tester);
      final gate = harness.bridge.startGate = Completer();

      await tapAndPump(tester, 'start-shift');

      expect(find.byType(EnRouteScreen), findsOneWidget);
      expect(harness.bridge.calls, contains('start'));
      expect(harness.bridge.calls, isNot(contains('sendNow')));
      expect(
        textIn('sharing-indicator', 'Iniciando el envío de ubicación…'),
        findsOneWidget,
      );

      gate.complete();
      await tester.pump();
      await tester.pump();

      expect(harness.bridge.calls, contains('sendNow'));
      expect(
        textIn('sharing-indicator', 'Iniciando el envío de ubicación…'),
        findsOneWidget,
      );

      harness.bridge.emit(
        StatusMessage(
          TrackingStatus(
            state: TrackingState.sharing,
            sessionId: 'session-1',
            startedAt: fixedNow,
            lastAccuracyM: 8,
          ),
        ),
      );
      await tester.pump();
      await tester.pump();

      expect(
        textIn('sharing-indicator', 'Compartiendo ubicación · GPS ±8 m'),
        findsOneWidget,
      );
    });

    testWidgets('the button shows it is loading while the POST waits', (
      tester,
    ) async {
      final reply = Completer<FakeReply>();
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          reply.future;
      await harness.pumpApp(tester);

      await tester.tap(byKey('start-shift'));
      await tester.pump();

      expect(
        find.descendant(
          of: byKey('start-shift'),
          matching: find.byType(CircularProgressIndicator),
        ),
        findsOneWidget,
      );
      expect(startButton(tester).onPressed, isNull);

      harness.backend.activeShift = shiftJson();
      reply.complete(FakeReply(201, shiftJson()));
      for (var i = 0; i < 6; i++) {
        await tester.pump(const Duration(milliseconds: 100));
      }

      expect(find.byType(EnRouteScreen), findsOneWidget);
    });

    testWidgets('opens the shift, starts tracking and goes to En ruta', (
      tester,
    ) async {
      harness.bridge.running = false;
      await harness.pumpApp(tester);

      await start(tester);

      final call = harness.backend.callsTo(FakeShiftBackend.startPath).single;
      expect(call.body, {
        'busId': 'bus-2',
        'direction': 'Outbound',
        'takeover': false,
      });
      expect(harness.bridge.calls, contains('start'));
      expect(harness.bridge.calls, isNot(contains('finish')));
      expect(harness.bridge.running, isTrue);
      expect(find.byType(EnRouteScreen), findsOneWidget);
      expect(find.text('En ruta · Int. 12 · 0 min'), findsOneWidget);
      expect(
        textIn('sharing-indicator', 'Iniciando el envío de ubicación…'),
        findsOneWidget,
      );
      expect(harness.bridge.calls, contains('sendNow'));
      expect(byKey('shift-notice'), findsNothing);
      expect(byKey('tracking-resumed'), findsNothing);
      expect(harness.repository.readSnapshot('driver-1')?.id, 'shift-1');
    });

    testWidgets('sends the chosen direction', (tester) async {
      await harness.pumpApp(tester);

      await tapKey(tester, 'direction-inbound');
      await start(tester);

      expect(
        harness.backend
            .callsTo(FakeShiftBackend.startPath)
            .single
            .body?['direction'],
        'Inbound',
      );
    });

    testWidgets('without the location permission it does not call MiBus', (
      tester,
    ) async {
      harness.gateway.access = LocationAccess.denied;
      await harness.pumpApp(tester);

      await start(tester);

      expect(harness.backend.callsTo(FakeShiftBackend.startPath), isEmpty);
      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(byKey('start-error'), findsNothing);
      expect(byKey('review-permissions'), findsOneWidget);
    });

    testWidgets('bus-in-shift asks for a takeover and resends with takeover', (
      tester,
    ) async {
      harness.backend.overrides[FakeShiftBackend.startPath] = (call) {
        if (call.body?['takeover'] != true) {
          return FakeReply.problem(
            409,
            'bus-in-shift',
            extensions: {'internalNumber': '12', 'driverName': 'Juan Pérez'},
          );
        }
        harness.backend.activeShift = shiftJson(
          busId: 'bus-2',
          internalNumber: '12',
          startedAt: fixedNow,
        );
        return FakeReply(201, harness.backend.activeShift);
      };
      await harness.pumpApp(tester);

      await tapAndPump(tester, 'start-shift');

      expect(find.text('¿Tomar el bus?'), findsOneWidget);
      expect(
        find.text(
          'El interno 12 está en turno con Juan Pérez. ¿Tomar el bus? Su '
          'turno se cerrará.',
        ),
        findsOneWidget,
      );

      await tapAndPump(tester, 'confirm-accept');
      await tester.pumpAndSettle();

      final calls = harness.backend.callsTo(FakeShiftBackend.startPath);
      expect(calls.map((call) => call.body?['takeover']), [false, true]);
      expect(find.byType(EnRouteScreen), findsOneWidget);
    });

    testWidgets('declining the takeover keeps the driver on Iniciar turno', (
      tester,
    ) async {
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          FakeReply.problem(409, 'bus-in-shift');
      await harness.pumpApp(tester);

      await tapAndPump(tester, 'start-shift');
      expect(
        find.text(
          'Ese bus está en turno con otro chofer. ¿Tomar el bus? Su turno se '
          'cerrará.',
        ),
        findsOneWidget,
      );
      await tapAndPump(tester, 'confirm-cancel');
      await tester.pumpAndSettle();

      expect(harness.backend.callsTo(FakeShiftBackend.startPath), hasLength(1));
      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(startButton(tester).onPressed, isNotNull);
    });

    testWidgets('driver-in-shift opens the existing shift in En ruta', (
      tester,
    ) async {
      harness.bridge.running = false;
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) {
        harness.backend.activeShift = shiftJson();
        return FakeReply.problem(409, 'driver-in-shift');
      };
      await harness.pumpApp(tester);

      await start(tester);

      expect(find.byType(EnRouteScreen), findsOneWidget);
      expect(find.text('En ruta · Int. 27 · 2 h 14 min'), findsOneWidget);
      expect(harness.bridge.calls, contains('start'));
    });

    for (final (type, message) in [
      (
        'no-published-route',
        'La línea no tiene recorrido publicado para ese sentido. Avisa a la '
            'central.',
      ),
      ('license-expired', 'Tu licencia está vencida. Habla con la central.'),
      (
        'driver-unavailable',
        'Tu cuenta no está habilitada para iniciar turno. Habla con la '
            'central.',
      ),
    ]) {
      testWidgets('$type shows its message', (tester) async {
        harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
            FakeReply.problem(type == 'no-published-route' ? 422 : 403, type);
        await harness.pumpApp(tester);

        await start(tester);

        expect(textIn('start-error', message), findsOneWidget);
        expect(find.byType(StartShiftScreen), findsOneWidget);
        expect(harness.bridge.calls, isNot(contains('start')));
      });
    }

    testWidgets('bus-unavailable shows its message and reloads the bus', (
      tester,
    ) async {
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          FakeReply.problem(409, 'bus-unavailable');
      await harness.pumpApp(tester);
      final before = harness.backend
          .callsTo(FakeShiftBackend.assignmentPath)
          .length;

      await start(tester);

      expect(
        textIn('start-error', 'Ese bus no está disponible. Elige otro.'),
        findsOneWidget,
      );
      expect(
        harness.backend.callsTo(FakeShiftBackend.assignmentPath).length,
        greaterThan(before),
      );
    });

    testWidgets('without signal it says so', (tester) async {
      harness.backend.offline.add(FakeShiftBackend.startPath);
      await harness.pumpApp(tester);

      await start(tester);

      expect(textIn('start-error', ShiftNotices.offline), findsOneWidget);
    });

    testWidgets(
      'if tracking fails with the shift open it goes to En ruta with Reintentar',
      (tester) async {
        harness.bridge
          ..running = false
          ..startError = Exception('servicio');
        await harness.pumpApp(tester);

        await start(tester);

        expect(find.byType(EnRouteScreen), findsOneWidget);
        expect(
          textIn('tracking-error', ShiftNotices.trackingStartFailed),
          findsOneWidget,
        );
        expect(
          find.text('No se está compartiendo tu ubicación'),
          findsOneWidget,
        );

        harness.bridge.startError = null;
        await tapKey(tester, 'tracking-retry');

        expect(
          harness.bridge.calls.where((call) => call == 'start'),
          hasLength(greaterThanOrEqualTo(2)),
        );
        expect(byKey('tracking-error'), findsNothing);
        expect(byKey('tracking-resumed'), findsNothing);
      },
    );
  });
}
