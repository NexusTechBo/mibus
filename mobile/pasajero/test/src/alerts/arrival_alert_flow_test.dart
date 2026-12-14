import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/alerts/alert_sheet.dart';
import 'package:mibus_pasajero/src/alerts/arrival_alert_monitor.dart';
import 'package:mibus_pasajero/src/alerts/arrival_alert_store.dart';
import 'package:mibus_pasajero/src/alerts/notification_gateway.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';

import '../fakes.dart';
import '../provider_harness.dart';

Future<void> _openDetail(WidgetTester tester, AppHarness harness) async {
  await harness.pumpApp(tester);
  harness.location.emit(heroinas);
  await tester.pumpAndSettle();
  harness.container
      .read(routerProvider)
      .push(AppRoutes.lineDetail(line105, Direction.outbound));
  await tester.pumpAndSettle();
  harness.feed.snapshot(line105, Direction.outbound, [
    busMovedFixture(progressM: 1000),
  ]);
  await tester.pump();
}

LineBusMoved _moved(int progressM, {int second = 20}) => LineBusMoved(
  busId: bus27,
  lat: -17.391,
  lng: -66.151,
  recordedAt: DateTime.utc(2026, 12, 10, 14, 0, second),
  speedKmh: 18,
  avgSpeedKmh: 18,
  progressM: progressM,
  routeId: routeOut,
);

Future<void> _tapNotify(WidgetTester tester) async {
  await tester.ensureVisible(find.byKey(const ValueKey('notify-me')));
  await tester.tap(find.byKey(const ValueKey('notify-me')));
  await tester.pumpAndSettle();
}

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('notifies while the app is open when the bus is 3 min away', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);

    expect(harness.notifications.permissionRequests, 1);
    expect(find.byKey(const ValueKey('alert-active')), findsOneWidget);
    expect(harness.store.values[arrivalAlertKey], isNotNull);
    expect(harness.notifications.shown, isEmpty);

    harness.feed.lineMoved(line105, Direction.outbound, _moved(2200));
    await tester.pumpAndSettle();

    expect(
      harness.notifications.shown.single.title,
      'Línea 105 · hacia La Cancha',
    );
    expect(harness.notifications.shown.single.body, 'La 105 llega en ~3 min');
    expect(harness.container.read(arrivalAlertProvider), isNull);
    expect(harness.store.values[arrivalAlertKey], isNull);
    expect(find.byKey(const ValueKey('notify-me')), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('does not notify for a bus that was already within 3 min', (
    tester,
  ) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();
    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineDetail(line105, Direction.outbound));
    await tester.pumpAndSettle();
    harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
    await tester.pump();

    await _tapNotify(tester);
    harness.feed.lineMoved(line105, Direction.outbound, _moved(2800));
    await tester.pumpAndSettle();

    expect(harness.notifications.shown, isEmpty);
    expect(harness.container.read(arrivalAlertProvider), isNotNull);
    await harness.unmount(tester);
  });

  testWidgets('schedules the alert in background and cancels it on return', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);

    sendToBackground(tester);
    await tester.pump();

    final scheduled =
        harness.notifications.scheduled[arrivalAlertNotificationId];
    expect(scheduled, isNotNull);
    expect(scheduled!.at, harness.clock.wall.add(const Duration(seconds: 220)));
    expect(scheduled.body, 'La 105 llegaría en ~3 min');
    expect(
      harness.container.read(arrivalAlertProvider)?.scheduledAt,
      scheduled.at,
    );

    bringToForeground(tester);
    await tester.pumpAndSettle();

    expect(
      harness.notifications.cancelled,
      contains(arrivalAlertNotificationId),
    );
    expect(harness.notifications.scheduled, isEmpty);
    final alert = harness.container.read(arrivalAlertProvider);
    expect(alert, isNotNull);
    expect(alert!.scheduledAt, isNull);
    await harness.unmount(tester);
  });

  testWidgets('forgets the alert if the scheduled one was delivered', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);
    sendToBackground(tester);
    await tester.pump();

    harness.clock.advance(const Duration(minutes: 4));
    harness.notifications.deliver(arrivalAlertNotificationId);
    bringToForeground(tester);
    await tester.pumpAndSettle();

    expect(harness.container.read(arrivalAlertProvider), isNull);
    expect(harness.notifications.cancelled, isEmpty);
    await harness.unmount(tester);
  });

  testWidgets('cancels a late scheduled alert and keeps following live', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);
    sendToBackground(tester);
    await tester.pump();

    harness.clock.advance(const Duration(minutes: 4));
    bringToForeground(tester);
    await tester.pumpAndSettle();

    expect(harness.notifications.cancelled, [arrivalAlertNotificationId]);
    expect(harness.notifications.scheduled, isEmpty);
    final alert = harness.container.read(arrivalAlertProvider);
    expect(alert, isNotNull);
    expect(alert!.scheduledAt, isNull);
    expect(harness.notifications.shown, isEmpty);
    await harness.unmount(tester);
  });

  testWidgets('does not mark the alert as scheduled if scheduling fails', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);
    harness.notifications.failSchedule = true;

    sendToBackground(tester);
    await tester.pump();

    final alert = harness.container.read(arrivalAlertProvider);
    expect(alert, isNotNull);
    expect(alert!.scheduledAt, isNull);
    await harness.unmount(tester);
  });

  testWidgets('keeps a delivered notification when the alert expires', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);
    sendToBackground(tester);
    await tester.pump();
    harness.notifications.deliver(arrivalAlertNotificationId);

    await tester.pump(const Duration(minutes: 45));
    await tester.pump();

    expect(harness.container.read(arrivalAlertProvider), isNull);
    expect(harness.notifications.cancelled, isEmpty);
    expect(harness.notifications.shown, hasLength(1));
    await harness.unmount(tester);
  });

  testWidgets('says it only alerts with the app open when no bus is coming', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);
    expect(find.textContaining(preciseAlertText), findsOneWidget);

    harness.feed.removed(
      const BusRemoved(
        busId: bus27,
        lineId: line105,
        direction: Direction.outbound,
      ),
    );
    await tester.pumpAndSettle();
    expect(harness.container.read(arrivalAlertHasBusProvider), isFalse);

    expect(find.textContaining(noBusAlertText), findsOneWidget);
    sendToBackground(tester);
    await tester.pump();
    expect(harness.notifications.scheduled, isEmpty);
    await harness.unmount(tester);
  });

  testWidgets('offers the settings when the alert channel is off', (
    tester,
  ) async {
    harness.notifications.access = NotificationAccess.channelDisabled;
    await _openDetail(tester, harness);
    await _tapNotify(tester);

    expect(find.text(alertChannelOffText), findsOneWidget);
    expect(harness.container.read(arrivalAlertProvider), isNull);

    await tester.tap(find.byKey(const ValueKey('alert-open-settings')));
    await tester.pumpAndSettle();
    expect(harness.notifications.settingsOpened, 1);
    await harness.unmount(tester);
  });

  testWidgets('explains how to enable notifications when they are denied', (
    tester,
  ) async {
    harness.notifications.grant = false;
    await _openDetail(tester, harness);
    await _tapNotify(tester);

    expect(
      find.text(
        'Activa las notificaciones de MiBus en los ajustes del celular para recibir el aviso.',
      ),
      findsOneWidget,
    );
    expect(harness.container.read(arrivalAlertProvider), isNull);
    await harness.unmount(tester);
  });

  testWidgets('keeps following the line from Home and cancels from the bell', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);

    await tester.tap(find.byTooltip('Volver'));
    tester
        .state<ScaffoldMessengerState>(find.byType(ScaffoldMessenger))
        .clearSnackBars();
    await tester.pumpAndSettle();

    expect(harness.feed.joined, [(line105, Direction.outbound)]);
    expect(find.byTooltip('Aviso activo: Línea 105'), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('alerts-button')));
    await tester.pumpAndSettle();
    expect(find.text('Línea 105 · hacia La Cancha'), findsOneWidget);
    expect(
      find.text('Para un aviso más preciso, deja MiBus abierta.'),
      findsOneWidget,
    );

    await tester.tap(find.byKey(const ValueKey('alert-sheet-cancel')));
    await tester.pumpAndSettle();

    expect(harness.container.read(arrivalAlertProvider), isNull);
    expect(find.byTooltip('Avisos de llegada'), findsOneWidget);
    expect(harness.feed.joined, isEmpty);
    await harness.unmount(tester);
  });

  testWidgets('expires 45 minutes after it was created', (tester) async {
    await _openDetail(tester, harness);
    await _tapNotify(tester);

    await tester.pump(const Duration(minutes: 45));
    await tester.pump();

    expect(harness.container.read(arrivalAlertProvider), isNull);
    expect(harness.notifications.shown, isEmpty);
    await harness.unmount(tester);
  });

  testWidgets('restores a scheduled alert: cancels it if still pending', (
    tester,
  ) async {
    final saved = {
      'lineId': line105,
      'direction': 'Outbound',
      'lineCode': '105',
      'destination': 'La Cancha',
      'createdAt': '2026-12-10T13:30:00Z',
      'expiresAt': '2026-12-10T14:15:00Z',
      'ignoredBusIds': <String>[],
      'scheduledAt': '2026-12-10T13:50:00Z',
    };
    harness.store.values[arrivalAlertKey] = saved;
    harness.notifications.scheduled[arrivalAlertNotificationId] = (
      at: DateTime.utc(2026, 12, 10, 13, 50),
      title: 'Línea 105 · hacia La Cancha',
      body: 'La 105 llegaría en ~3 min',
    );
    await harness.pumpApp(tester);
    await tester.pumpAndSettle();

    expect(harness.notifications.cancelled, [arrivalAlertNotificationId]);
    expect(harness.container.read(arrivalAlertProvider)?.scheduledAt, isNull);
    await harness.unmount(tester);

    final delivered = AppHarness();
    delivered.store.values[arrivalAlertKey] = saved;
    await delivered.pumpApp(tester);
    await tester.pumpAndSettle();

    expect(delivered.container.read(arrivalAlertProvider), isNull);
    expect(delivered.store.values[arrivalAlertKey], isNull);
    expect(delivered.notifications.cancelled, isEmpty);
    await delivered.unmount(tester);
  });

  testWidgets('restores a saved alert and drops an expired one', (
    tester,
  ) async {
    harness.store.values[arrivalAlertKey] = {
      'lineId': line105,
      'direction': 'Outbound',
      'lineCode': '105',
      'destination': 'La Cancha',
      'createdAt': '2026-12-10T13:30:00Z',
      'expiresAt': '2026-12-10T14:15:00Z',
      'ignoredBusIds': <String>[],
      'scheduledAt': null,
    };
    await harness.pumpApp(tester);
    expect(harness.container.read(arrivalAlertProvider)?.lineCode, '105');
    await harness.unmount(tester);

    final expired = AppHarness();
    expired.store.values[arrivalAlertKey] = {
      ...harness.store.values[arrivalAlertKey]! as Map<String, Object?>,
      'expiresAt': '2026-12-10T13:59:00Z',
    };
    await expired.pumpApp(tester);
    expect(expired.container.read(arrivalAlertProvider), isNull);
    expect(expired.store.values[arrivalAlertKey], isNull);
    await expired.unmount(tester);
  });
}
