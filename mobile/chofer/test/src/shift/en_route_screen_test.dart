import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/permissions/permission_gateway.dart';
import 'package:mibus_chofer/src/permissions/permissions_screen.dart';
import 'package:mibus_chofer/src/shift/en_route_screen.dart';
import 'package:mibus_chofer/src/shift/shift_messages.dart';
import 'package:mibus_chofer/src/shift/start_shift_screen.dart';
import 'package:mibus_chofer/src/tracking/diagnostics_screen.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../auth/fakes.dart';
import 'shift_harness.dart';

TrackingStatus status(
  TrackingState state, {
  double? accuracy,
  int pending = 0,
  Map<String, Object?>? neighbors,
  Map<String, Object?>? progress,
}) => TrackingStatus(
  state: state,
  sessionId: 'session-1',
  startedAt: shiftStartedAt,
  lastAccuracyM: accuracy,
  pending: pending,
  neighbors: neighbors == null ? null : BusNeighbors.fromJson(neighbors),
  progress: progress == null ? null : BusProgress.fromJson(progress),
);

void main() {
  late ShiftHarness harness;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
    harness.backend
      ..activeShift = shiftJson(
        occupancy: occupancyJson(
          'Seats',
          fixedNow.subtract(const Duration(minutes: 5)),
        ),
      )
      ..neighbors = neighborsJson(ahead: neighborJson('08', 6))
      ..progress = progressJson();
  });

  tearDown(() => harness.dispose());

  Future<void> pumpEnRoute(WidgetTester tester) async {
    await harness.pumpApp(tester);
    expect(find.byType(EnRouteScreen), findsOneWidget);
  }

  Future<void> emit(WidgetTester tester, ServiceMessage message) async {
    harness.bridge.emit(message);
    await tester.pumpAndSettle();
  }

  Future<void> confirm(WidgetTester tester, String key) async {
    await tapKey(tester, key);
    await tapKey(tester, 'confirm-accept');
  }

  group('header and trip', () {
    testWidgets('shows bus, elapsed time, trip, direction and ends', (
      tester,
    ) async {
      await pumpEnRoute(tester);

      expect(find.text('En ruta · Int. 27 · 2 h 14 min'), findsOneWidget);
      expect(textIn('trip-card', 'Vuelta 3'), findsOneWidget);
      expect(textIn('trip-card', 'Ida'), findsOneWidget);
      expect(textIn('trip-card', 'hacia La Cancha'), findsOneWidget);
      expect(textIn('trip-card', 'Cala Cala'), findsOneWidget);
      expect(textIn('trip-card', 'La Cancha'), findsOneWidget);
      expect(find.text('Llegué a La Cancha · iniciar Vuelta'), findsOneWidget);
    });

    testWidgets('the elapsed time follows the local clock', (tester) async {
      await pumpEnRoute(tester);

      harness.clock.advance(const Duration(minutes: 30));
      await tester.pump(const Duration(seconds: 30));

      expect(find.text('En ruta · Int. 27 · 2 h 44 min'), findsOneWidget);
    });

    testWidgets('back minimizes the app instead of leaving En ruta', (
      tester,
    ) async {
      await pumpEnRoute(tester);

      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();

      expect(harness.minimizeCount, 1);
      expect(find.byType(EnRouteScreen), findsOneWidget);
    });
  });

  group('neighbors', () {
    testWidgets('with data and with null', (tester) async {
      await pumpEnRoute(tester);

      expect(textIn('neighbor-ahead', 'Bus delante'), findsOneWidget);
      expect(textIn('neighbor-ahead', 'Int. 08 · 6 min'), findsOneWidget);
      expect(textIn('neighbor-behind', 'Bus detrás'), findsOneWidget);
      expect(textIn('neighbor-behind', 'Sin bus cerca'), findsOneWidget);
    });

    testWidgets('the service status replaces the assignment data', (
      tester,
    ) async {
      await pumpEnRoute(tester);

      await emit(
        tester,
        StatusMessage(
          status(
            TrackingState.sharing,
            neighbors: neighborsJson(
              ahead: neighborJson('05', 0),
              behind: neighborJson('40', 11),
            ),
          ),
        ),
      );

      expect(textIn('neighbor-ahead', 'Int. 05 · 1 min'), findsOneWidget);
      expect(textIn('neighbor-behind', 'Int. 40 · 11 min'), findsOneWidget);

      await emit(tester, StatusMessage(status(TrackingState.sharing)));

      expect(textIn('neighbor-ahead', 'Sin bus cerca'), findsOneWidget);
      expect(textIn('neighbor-behind', 'Sin bus cerca'), findsOneWidget);
    });
  });

  group('progress', () {
    testWidgets('shows the percentage and the bar for the current trip', (
      tester,
    ) async {
      await pumpEnRoute(tester);

      expect(find.text('62 % del recorrido'), findsOneWidget);
      expect(byKey('trip-progress-bar'), findsOneWidget);

      await emit(
        tester,
        StatusMessage(
          status(
            TrackingState.sharing,
            progress: progressJson(progressM: 9000),
          ),
        ),
      );

      expect(find.text('90 % del recorrido'), findsOneWidget);
      expect(byKey('trip-progress-note'), findsNothing);
    });

    testWidgets('without data it says Calculando avance…', (tester) async {
      harness.backend.progress = null;

      await pumpEnRoute(tester);

      expect(byKey('trip-progress-text'), findsNothing);
      expect(byKey('trip-progress-bar'), findsNothing);
      expect(
        textIn('trip-progress-note', 'Calculando avance…'),
        findsOneWidget,
      );
    });

    testWidgets('a progress of another trip is not shown', (tester) async {
      harness.backend.progress = progressJson(tripId: 'trip-2');

      await pumpEnRoute(tester);

      expect(byKey('trip-progress-text'), findsNothing);
      expect(byKey('trip-progress-bar'), findsNothing);
      expect(
        textIn('trip-progress-note', 'Calculando avance…'),
        findsOneWidget,
      );
    });

    testWidgets('after 60 s without data it says the bus is off the route', (
      tester,
    ) async {
      harness.backend.progress = null;
      await pumpEnRoute(tester);

      harness.clock.advance(const Duration(seconds: 59));
      await tester.pump(const Duration(seconds: 59));
      expect(
        textIn('trip-progress-note', 'Calculando avance…'),
        findsOneWidget,
      );

      harness.clock.advance(const Duration(seconds: 2));
      await tester.pump(const Duration(seconds: 2));
      expect(
        textIn(
          'trip-progress-note',
          'Sin avance: el bus está fuera de la ruta',
        ),
        findsOneWidget,
      );

      await emit(
        tester,
        StatusMessage(status(TrackingState.sharing, progress: progressJson())),
      );

      expect(byKey('trip-progress-note'), findsNothing);
      expect(find.text('62 % del recorrido'), findsOneWidget);
    });
  });

  group('occupancy', () {
    testWidgets('the last mark is selected and announced', (tester) async {
      final semantics = tester.ensureSemantics();
      await pumpEnRoute(tester);

      expect(
        tester.getSemantics(find.bySemanticsLabel('Ocupación: Con asientos')),
        isSemantics(isButton: true, isSelected: true),
      );
      for (final label in ['Vacío', 'Lleno']) {
        expect(
          tester.getSemantics(find.bySemanticsLabel('Ocupación: $label')),
          isSemantics(isButton: true, isSelected: false),
        );
      }
      expect(byKey('occupancy-hint'), findsNothing);
      semantics.dispose();
    });

    testWidgets('a tap sends the level without confirmation', (tester) async {
      final semantics = tester.ensureSemantics();
      await pumpEnRoute(tester);

      await tapKey(tester, 'occupancy-full');

      expect(
        harness.backend
            .callsTo(FakeShiftBackend.occupancyPath('shift-1'))
            .single
            .body,
        {'level': 'Full'},
      );
      expect(find.byType(AlertDialog), findsNothing);
      expect(
        tester.getSemantics(find.bySemanticsLabel('Ocupación: Lleno')),
        isSemantics(isSelected: true),
      );
      expect(byKey('occupancy-hint'), findsNothing);
      expect(harness.repository.readPendingOccupancy(), isNull);
      semantics.dispose();
    });

    testWidgets('without signal it stays pending and retries every 15 s', (
      tester,
    ) async {
      final occupancy = FakeShiftBackend.occupancyPath('shift-1');
      harness.backend.offline.add(occupancy);
      await pumpEnRoute(tester);

      await tapKey(tester, 'occupancy-empty');

      expect(
        textIn(
          'occupancy-hint',
          'Sin señal: se enviará cuando vuelva la conexión.',
        ),
        findsOneWidget,
      );
      expect(
        find.descendant(
          of: byKey('occupancy-empty'),
          matching: find.byIcon(Icons.schedule),
        ),
        findsOneWidget,
      );
      expect(
        harness.repository.readPendingOccupancy()?.level,
        OccupancyLevel.empty,
      );
      final semantics = tester.ensureSemantics();
      await tester.pump();
      expect(
        find.bySemanticsLabel('Ocupación: Vacío, pendiente de envío'),
        findsOneWidget,
      );
      semantics.dispose();

      harness.backend.offline.clear();
      await tester.pump(const Duration(seconds: 15));
      await tester.pumpAndSettle();

      expect(harness.backend.callsTo(occupancy), hasLength(2));
      expect(byKey('occupancy-hint'), findsNothing);
      expect(find.byIcon(Icons.schedule), findsNothing);
      expect(harness.repository.readPendingOccupancy(), isNull);
    });

    testWidgets('a mark older than 20 minutes is shown as stale', (
      tester,
    ) async {
      harness.backend.activeShift = shiftJson(
        occupancy: occupancyJson(
          'Full',
          fixedNow.subtract(const Duration(minutes: 21)),
        ),
      );
      final semantics = tester.ensureSemantics();
      await pumpEnRoute(tester);

      expect(
        textIn('occupancy-hint', 'Actualiza la ocupación.'),
        findsOneWidget,
      );
      for (final label in ['Vacío', 'Con asientos', 'Lleno']) {
        expect(
          tester.getSemantics(find.bySemanticsLabel('Ocupación: $label')),
          isSemantics(isSelected: false),
        );
      }
      semantics.dispose();
    });

    testWidgets('a fresh mark becomes stale when 20 minutes pass', (
      tester,
    ) async {
      await pumpEnRoute(tester);
      expect(byKey('occupancy-hint'), findsNothing);

      harness.clock.advance(const Duration(minutes: 15));
      await tester.pump(const Duration(seconds: 30));
      expect(byKey('occupancy-hint'), findsNothing);

      harness.clock.advance(const Duration(minutes: 1));
      await tester.pump(const Duration(seconds: 30));
      expect(
        textIn('occupancy-hint', 'Actualiza la ocupación.'),
        findsOneWidget,
      );
    });

    testWidgets('without any mark it asks to mark it', (tester) async {
      harness.backend.activeShift = shiftJson();

      await pumpEnRoute(tester);

      expect(textIn('occupancy-hint', 'Marca cómo va el bus.'), findsOneWidget);
    });

    testWidgets('409 shift-closed goes back to Iniciar turno', (tester) async {
      harness.backend.overrides[FakeShiftBackend.occupancyPath(
        'shift-1',
      )] = (_) {
        harness.backend.activeShift = null;
        return FakeReply.problem(409, 'shift-closed');
      };
      await pumpEnRoute(tester);

      await tapKey(tester, 'occupancy-full');

      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(textIn('shift-notice', ShiftNotices.shiftClosed), findsOneWidget);
      expect(harness.bridge.calls, contains('finish'));
    });
  });

  group('switch direction', () {
    testWidgets('canceling the confirmation changes nothing', (tester) async {
      await pumpEnRoute(tester);

      await tapKey(tester, 'switch-direction');

      expect(find.text('¿Llegaste a La Cancha?'), findsOneWidget);
      expect(
        find.text(
          'Se cerrará esta vuelta y empezará la Vuelta hacia Cala Cala.',
        ),
        findsOneWidget,
      );
      expect(find.text('Sí, iniciar Vuelta'), findsOneWidget);

      await tapKey(tester, 'confirm-cancel');

      expect(
        harness.backend.callsTo(FakeShiftBackend.switchPath('shift-1')),
        isEmpty,
      );
      expect(textIn('trip-card', 'Vuelta 3'), findsOneWidget);
    });

    testWidgets('the new trip says Calculando avance… until its progress', (
      tester,
    ) async {
      await pumpEnRoute(tester);
      expect(byKey('trip-progress-bar'), findsOneWidget);

      await confirm(tester, 'switch-direction');

      expect(textIn('trip-card', 'Vuelta 4'), findsOneWidget);
      expect(byKey('trip-progress-bar'), findsNothing);
      expect(
        textIn('trip-progress-note', 'Calculando avance…'),
        findsOneWidget,
      );
      expect(harness.bridge.calls, contains('sendNow'));

      await emit(
        tester,
        StatusMessage(
          status(
            TrackingState.sharing,
            progress: progressJson(tripId: 'trip-4', progressM: 500),
          ),
        ),
      );

      expect(byKey('trip-progress-note'), findsNothing);
      expect(find.text('5 % del recorrido'), findsOneWidget);
    });

    testWidgets('after confirming it starts the other trip and marks Vacío', (
      tester,
    ) async {
      final semantics = tester.ensureSemantics();
      await pumpEnRoute(tester);

      await confirm(tester, 'switch-direction');

      expect(
        harness.backend
            .callsTo(FakeShiftBackend.switchPath('shift-1'))
            .single
            .body,
        {'direction': 'Inbound'},
      );
      expect(
        harness.backend
            .callsTo(FakeShiftBackend.occupancyPath('shift-1'))
            .single
            .body,
        {'level': 'Empty'},
      );
      expect(textIn('trip-card', 'Vuelta 4'), findsOneWidget);
      expect(textIn('trip-card', 'Vuelta'), findsOneWidget);
      expect(textIn('trip-card', 'hacia Cala Cala'), findsOneWidget);
      expect(byKey('trip-progress-text'), findsNothing);
      expect(find.text('Llegué a Cala Cala · iniciar Ida'), findsOneWidget);
      expect(
        tester.getSemantics(find.bySemanticsLabel('Ocupación: Vacío')),
        isSemantics(isSelected: true),
      );
      semantics.dispose();
    });

    testWidgets('409 shift-closed goes back to Iniciar turno', (tester) async {
      harness.backend.overrides[FakeShiftBackend.switchPath('shift-1')] = (_) {
        harness.backend.activeShift = null;
        return FakeReply.problem(409, 'shift-closed');
      };
      await pumpEnRoute(tester);

      await confirm(tester, 'switch-direction');

      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(textIn('shift-notice', ShiftNotices.shiftClosed), findsOneWidget);
      expect(harness.repository.readSnapshot('driver-1'), isNull);
    });

    testWidgets('without signal it explains and stays on the trip', (
      tester,
    ) async {
      harness.backend.offline.add(FakeShiftBackend.switchPath('shift-1'));
      await pumpEnRoute(tester);

      await confirm(tester, 'switch-direction');

      expect(find.text(ShiftNotices.offline), findsOneWidget);
      expect(textIn('trip-card', 'Vuelta 3'), findsOneWidget);
    });
  });

  group('end', () {
    testWidgets('canceling keeps the driver on the route', (tester) async {
      await pumpEnRoute(tester);

      await tapKey(tester, 'end-shift');

      expect(find.text('¿Terminar el turno?'), findsOneWidget);
      expect(find.text('Terminar turno'), findsOneWidget);
      expect(find.text('Seguir en ruta'), findsOneWidget);

      await tapKey(tester, 'confirm-cancel');

      expect(find.byType(EnRouteScreen), findsOneWidget);
      expect(harness.bridge.calls, isNot(contains('finish')));
      expect(
        harness.backend.callsTo(FakeShiftBackend.endPath('shift-1')),
        isEmpty,
      );
    });

    testWidgets('confirming stops tracking, ends the shift and goes back', (
      tester,
    ) async {
      await pumpEnRoute(tester);

      await confirm(tester, 'end-shift');

      expect(harness.bridge.calls, contains('finish'));
      expect(
        harness.backend.callsTo(FakeShiftBackend.endPath('shift-1')),
        hasLength(1),
      );
      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(byKey('shift-notice'), findsNothing);
      expect(harness.repository.readPendingEnd('driver-1'), isNull);
      expect(harness.repository.readSnapshot('driver-1'), isNull);
    });

    testWidgets('without signal it leaves pendingEnd and retries', (
      tester,
    ) async {
      final end = FakeShiftBackend.endPath('shift-1');
      harness.backend.offline.add(end);
      await pumpEnRoute(tester);

      await confirm(tester, 'end-shift');

      expect(harness.bridge.calls, contains('finish'));
      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(textIn('shift-notice', ShiftNotices.endPending), findsOneWidget);
      expect(harness.repository.readPendingEnd('driver-1'), 'shift-1');
      expect(harness.backend.activeShift, isNotNull);

      await tester.pump(const Duration(seconds: 15));
      await tester.pumpAndSettle();
      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(harness.repository.readPendingEnd('driver-1'), 'shift-1');

      harness.backend.offline.clear();
      await tester.pump(const Duration(seconds: 15));
      await tester.pumpAndSettle();

      expect(harness.backend.callsTo(end).length, greaterThanOrEqualTo(3));
      expect(harness.backend.activeShift, isNull);
      expect(harness.repository.readPendingEnd('driver-1'), isNull);
      expect(find.byType(StartShiftScreen), findsOneWidget);
    });

    testWidgets('a pending end is retried when the app opens again', (
      tester,
    ) async {
      harness.repository
        ..saveSnapshot(
          'driver-1',
          DriverShiftResponse.fromJson(harness.backend.activeShift!),
        )
        ..savePendingEnd('driver-1', 'shift-1');

      await harness.pumpApp(tester);

      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(
        harness.backend.callsTo(FakeShiftBackend.endPath('shift-1')),
        isNotEmpty,
      );
      expect(harness.repository.readPendingEnd('driver-1'), isNull);
      expect(harness.bridge.calls, isNot(contains('start')));
    });
  });

  testWidgets('stopped(shiftClosed) from the service goes back with notice', (
    tester,
  ) async {
    await pumpEnRoute(tester);
    harness.backend.activeShift = null;

    await emit(tester, const StoppedMessage(StopReason.shiftClosed));

    expect(find.byType(StartShiftScreen), findsOneWidget);
    expect(textIn('shift-notice', ShiftNotices.shiftClosed), findsOneWidget);
    expect(harness.bridge.calls, isNot(contains('finish')));

    await tapKey(tester, 'shift-notice-dismiss');

    expect(byKey('shift-notice'), findsNothing);
  });

  group('sharing indicator', () {
    testWidgets('shows sharing, offline with saved positions and GPS off', (
      tester,
    ) async {
      await pumpEnRoute(tester);
      expect(
        textIn('sharing-indicator', 'Iniciando el envío de ubicación…'),
        findsOneWidget,
      );

      await emit(
        tester,
        StatusMessage(status(TrackingState.sharing, accuracy: 7.6)),
      );
      expect(
        textIn('sharing-indicator', 'Compartiendo ubicación · GPS ±8 m'),
        findsOneWidget,
      );

      await emit(
        tester,
        StatusMessage(status(TrackingState.offline, pending: 12)),
      );
      expect(
        textIn('sharing-indicator', 'Sin señal · 12 posiciones guardadas'),
        findsOneWidget,
      );

      await emit(
        tester,
        StatusMessage(status(TrackingState.offline, pending: 1)),
      );
      expect(
        textIn('sharing-indicator', 'Sin señal · 1 posición guardada'),
        findsOneWidget,
      );

      await emit(tester, StatusMessage(status(TrackingState.gpsOff)));
      expect(
        textIn('sharing-indicator', 'Enciende el GPS del celular'),
        findsOneWidget,
      );
    });

    testWidgets('a service stopped by an error offers Reintentar', (
      tester,
    ) async {
      await pumpEnRoute(tester);

      await emit(tester, const StoppedMessage(StopReason.error));

      expect(
        textIn('sharing-indicator', 'No se está compartiendo tu ubicación'),
        findsOneWidget,
      );
      expect(
        textIn('tracking-error', ShiftNotices.trackingStoppedWithError),
        findsOneWidget,
      );
      expect(find.byType(EnRouteScreen), findsOneWidget);

      harness.bridge.running = false;
      await tapKey(tester, 'tracking-retry');

      expect(harness.bridge.calls, contains('start'));
      expect(byKey('tracking-error'), findsNothing);
    });

    testWidgets('the header dot follows the service state', (tester) async {
      Color dot() =>
          ((tester.widget<Container>(byKey('status-dot')).decoration!
                  as BoxDecoration)
              .color)!;
      await pumpEnRoute(tester);

      await emit(tester, StatusMessage(status(TrackingState.sharing)));
      expect(dot(), MiBusColors.success);

      await emit(tester, StatusMessage(status(TrackingState.offline)));
      expect(dot(), MiBusColors.bus);

      await emit(tester, StatusMessage(status(TrackingState.gpsWeak)));
      expect(dot(), MiBusColors.bus);

      await emit(tester, StatusMessage(status(TrackingState.gpsOff)));
      expect(dot(), MiBusColors.dangerText);

      await emit(tester, StatusMessage(status(TrackingState.sharing)));
      await emit(tester, const StoppedMessage(StopReason.error));
      expect(dot(), MiBusColors.dangerText);
    });

    testWidgets('the indicator exposes the long press to TalkBack', (
      tester,
    ) async {
      final semantics = tester.ensureSemantics();
      await pumpEnRoute(tester);

      expect(
        tester.getSemantics(byKey('sharing-indicator')),
        isSemantics(
          hint: 'Mantén presionado para ver el diagnóstico',
          hasLongPressAction: true,
        ),
      );
      semantics.dispose();
    });

    testWidgets('a long press opens Diagnóstico', (tester) async {
      await pumpEnRoute(tester);

      await tester.longPress(byKey('sharing-indicator'));
      await tester.pumpAndSettle();

      expect(find.byType(DiagnosticsScreen), findsOneWidget);
    });
  });

  group('permissions', () {
    testWidgets('a missing permission shows Revisar permisos', (tester) async {
      harness.gateway.access = LocationAccess.denied;
      await pumpEnRoute(tester);

      expect(
        find.text('MiBus necesita permiso de ubicación para iniciar.'),
        findsOneWidget,
      );

      await tapKey(tester, 'review-permissions');

      expect(find.byType(PermissionsScreen), findsOneWidget);
    });

    testWidgets('with every permission there is no banner', (tester) async {
      await pumpEnRoute(tester);

      expect(byKey('review-permissions'), findsNothing);
    });
  });

  group('resume (D17)', () {
    testWidgets('pulling the notification shade down does not check again', (
      tester,
    ) async {
      await pumpEnRoute(tester);
      harness.bridge.running = false;
      final before = harness.backend
          .callsTo(FakeShiftBackend.assignmentPath)
          .length;

      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      await tester.pump();
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpAndSettle();

      expect(
        harness.backend.callsTo(FakeShiftBackend.assignmentPath),
        hasLength(before),
      );
      expect(harness.bridge.calls, isNot(contains('start')));
    });

    testWidgets('restarts a stopped service and warns the driver', (
      tester,
    ) async {
      harness.bridge.running = false;

      await pumpEnRoute(tester);

      expect(
        harness.bridge.calls.where((call) => call == 'start'),
        hasLength(1),
      );
      expect(textIn('tracking-resumed', ShiftNotices.resumed), findsOneWidget);

      await tapKey(tester, 'tracking-resumed-dismiss');

      expect(byKey('tracking-resumed'), findsNothing);
    });

    testWidgets('a running service is not restarted', (tester) async {
      await pumpEnRoute(tester);

      expect(harness.bridge.calls, isNot(contains('start')));
      expect(harness.bridge.calls, contains('requestStatus'));
      expect(byKey('tracking-resumed'), findsNothing);
    });

    testWidgets('without signal it opens En ruta from the local snapshot', (
      tester,
    ) async {
      harness.repository.saveSnapshot(
        'driver-1',
        DriverShiftResponse.fromJson(harness.backend.activeShift!),
      );
      harness.backend.allOffline = true;
      harness.bridge.running = false;

      await pumpEnRoute(tester);

      expect(find.text('En ruta · Int. 27 · 2 h 14 min'), findsOneWidget);
      expect(
        harness.bridge.calls.where((call) => call == 'start'),
        hasLength(1),
      );
      expect(textIn('tracking-resumed', ShiftNotices.resumed), findsOneWidget);
    });

    testWidgets('the app coming back to the foreground checks again', (
      tester,
    ) async {
      await pumpEnRoute(tester);
      harness.bridge.running = false;
      final before = harness.backend
          .callsTo(FakeShiftBackend.assignmentPath)
          .length;

      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.paused);
      await tester.pump();
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpAndSettle();

      expect(
        harness.backend.callsTo(FakeShiftBackend.assignmentPath).length,
        greaterThan(before),
      );
      expect(harness.bridge.calls, contains('start'));
      expect(textIn('tracking-resumed', ShiftNotices.resumed), findsOneWidget);
    });
  });
}
