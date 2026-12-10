import 'dart:async';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/token_refresher.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';
import 'package:mibus_chofer/src/tracking/backoff_policy.dart';
import 'package:mibus_chofer/src/tracking/gps_source.dart';
import 'package:mibus_chofer/src/tracking/position_sender.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_chofer/src/tracking/sqlite_position_queue.dart';
import 'package:mibus_chofer/src/tracking/tracking_engine.dart';
import 'package:mibus_chofer/src/tracking/tracking_notification.dart';
import 'package:mibus_chofer/src/tracking/tracking_task_handler.dart';

import 'fakes.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

const _noShift = TransportException(
  'Sin turno activo: no-active-shift: El chofer no tiene un turno activo',
  noActiveShift: true,
);

Future<void> _waitUntil(
  bool Function() condition, {
  Duration timeout = const Duration(seconds: 3),
}) async {
  final watch = Stopwatch()..start();
  while (!condition()) {
    if (watch.elapsed > timeout) {
      throw TimeoutException('La condición no se cumplió', timeout);
    }
    await Future<void>.delayed(const Duration(milliseconds: 5));
  }
}

void main() {
  late LocalDb db;
  late FakeGps gps;
  late FakeTransport transport;
  late FakeClock clock;
  late List<Object> sent;
  late List<String> notifications;
  late int stopServiceCount;
  late int disposeCount;
  late int verifications;
  late ShiftCheck shiftCheck;
  late TrackingCallbacks callbacks;
  late TrackingTaskHandler handler;

  Future<TrackingRuntime?> defaultFactory(TrackingCallbacks given) async {
    callbacks = given;
    final engine = TrackingEngine(
      gps: gps,
      transport: transport,
      queue: SqlitePositionQueue(
        db,
        driverId: 'driver-1',
        sessionId: _sessionId,
        now: clock.now,
      ),
      verifyShift: () async {
        verifications++;
        return shiftCheck;
      },
      config: const TrackingEngineConfig(
        finishTimeout: Duration(seconds: 2),
        backoff: BackoffPolicy(
          minDelay: Duration(milliseconds: 20),
          maxDelay: Duration(milliseconds: 40),
          jitter: 0,
        ),
      ),
      random: ConstantRandom(),
      now: clock.now,
      onStatus: given.onStatus,
      onStopped: given.onStopped,
    );
    return TrackingRuntime(engine: engine, dispose: () async => disposeCount++);
  }

  TrackingTaskHandler createHandler({
    TrackingRuntimeFactory? runtimeFactory,
    Duration statusInterval = const Duration(seconds: 1),
    Duration finalNoticeDuration = Duration.zero,
  }) => handler = TrackingTaskHandler(
    runtimeFactory: runtimeFactory ?? defaultFactory,
    now: clock.now,
    sendToMain: sent.add,
    updateNotification: (text) async => notifications.add(text),
    stopService: () async => stopServiceCount++,
    statusInterval: statusInterval,
    finalNoticeDuration: finalNoticeDuration,
  );

  List<ServiceMessage> messages() => [
    for (final data in sent) ?ServiceMessage.fromMap(data),
  ];

  List<StopReason> stoppedReasons() => [
    for (final message in messages())
      if (message case StoppedMessage(:final reason)) reason,
  ];

  List<TrackingStatus> statuses() => [
    for (final message in messages())
      if (message case StatusMessage(:final status)) status,
  ];

  GpsFix fix() => GpsFix(
    lat: -17.3935,
    lng: -66.157,
    accuracyM: 8,
    speedKmh: 25,
    timestamp: clock.now(),
  );

  setUp(() {
    db = LocalDb.inMemory();
    gps = FakeGps();
    transport = FakeTransport();
    clock = FakeClock(_t0);
    sent = [];
    notifications = [];
    stopServiceCount = 0;
    disposeCount = 0;
    verifications = 0;
    shiftCheck = ShiftCheck.active;
  });

  tearDown(() async {
    await handler.engine?.stop();
    db.close();
  });

  group('TrackingTaskHandler start', () {
    test('starts the engine and tells the UI and the notification', () async {
      createHandler();

      await handler.onStart(_t0, TaskStarter.developer);

      expect(handler.engine?.isRunning, isTrue);
      expect(gps.listenCount, 1);
      expect(statuses().last.state, TrackingState.starting);
      expect(notifications, ['Buscando señal de GPS…']);
      expect(stopServiceCount, 0);
      expect(verifications, 0);
    });

    test('verifies the shift when the system restarted the service', () async {
      shiftCheck = ShiftCheck.active;
      createHandler();

      await handler.onStart(_t0, TaskStarter.system);
      await pumpEventQueue();

      expect(verifications, 1);
      expect(handler.engine?.isRunning, isTrue);
    });

    test('stops by itself when the system restarted it after the shift '
        'closed', () async {
      shiftCheck = ShiftCheck.closed;
      createHandler();

      await handler.onStart(_t0, TaskStarter.system);
      await _waitUntil(() => stopServiceCount > 0);

      expect(stoppedReasons(), [StopReason.shiftClosed]);
      expect(notifications.last, 'Tu turno terminó');
    });

    test('without a session it reports authLost and stops', () async {
      createHandler(runtimeFactory: (_) async => null);

      await handler.onStart(_t0, TaskStarter.system);
      await _waitUntil(() => stopServiceCount > 0);

      expect(handler.engine, isNull);
      expect(stoppedReasons(), [StopReason.authLost]);
      expect(notifications, [authLostNotificationText]);
      expect(stopServiceCount, 1);
    });

    test(
      'when the runtime cannot be built it reports error and stops',
      () async {
        createHandler(
          runtimeFactory: (_) => Future.error(StateError('sin base local')),
        );

        await handler.onStart(_t0, TaskStarter.developer);

        expect(handler.engine, isNull);
        expect(stoppedReasons(), [StopReason.error]);
        expect(notifications, [startFailedNotificationText]);
        expect(stopServiceCount, 1);
      },
    );

    test('disposes a runtime that finished building after onDestroy', () async {
      final building = Completer<TrackingRuntime?>();
      createHandler(
        runtimeFactory: (given) async {
          final runtime = await defaultFactory(given);
          await building.future;
          return runtime;
        },
      );

      final starting = handler.onStart(_t0, TaskStarter.developer);
      await handler.onDestroy(_t0, false);
      building.complete();
      await starting;

      expect(disposeCount, 1);
      expect(handler.engine, isNull);
      expect(gps.listenCount, 0);
    });
  });

  group('TrackingTaskHandler messages from the UI', () {
    test('answers requestStatus with the current status', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);
      sent.clear();

      handler.onReceiveData(const RequestStatusMessage().toMap());

      expect(statuses().single.sessionId, _sessionId);
    });

    test('sendNow makes the engine send the next fix right away', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);
      GpsFix still() => GpsFix(
        lat: -17.3935,
        lng: -66.157,
        accuracyM: 8,
        timestamp: clock.now(),
      );
      gps.emit(still());
      await pumpEventQueue();
      clock.advance(const Duration(seconds: 5));
      gps.emit(still());
      await pumpEventQueue();
      expect(handler.engine!.status.enqueued, 1);

      handler.onReceiveData(const SendNowMessage().toMap());
      clock.advance(const Duration(seconds: 5));
      gps.emit(still());
      await pumpEventQueue();

      expect(handler.engine!.status.enqueued, 2);
    });

    test('finish sends what is left and answers stopped ended', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);
      final gate = Completer<void>();
      transport.handler = (batch) async {
        await gate.future;
        return FakeTransport.confirmAll(batch);
      };
      gps.emit(fix());
      await pumpEventQueue();

      handler.onReceiveData(const FinishMessage().toMap());
      await pumpEventQueue();
      expect(gps.hasListener, isFalse);
      expect(stoppedReasons(), isEmpty);
      gate.complete();
      await _waitUntil(() => stoppedReasons().isNotEmpty);

      expect(stoppedReasons(), [StopReason.ended]);
      expect(statuses().last.pending, 0);
      expect(stopServiceCount, 0);
    });

    test('onDestroy without an engine still answers stopped ended', () async {
      createHandler(
        runtimeFactory: (_) => Completer<TrackingRuntime?>().future,
      );
      unawaited(handler.onStart(_t0, TaskStarter.developer));

      await handler.onDestroy(_t0, false);

      expect(stoppedReasons(), [StopReason.ended]);
    });

    test('finish without an engine answers stopped ended', () async {
      createHandler(
        runtimeFactory: (_) => Completer<TrackingRuntime?>().future,
      );
      unawaited(handler.onStart(_t0, TaskStarter.developer));

      handler.onReceiveData(const FinishMessage().toMap());

      expect(stoppedReasons(), [StopReason.ended]);
    });

    test('ignores messages of another version', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);
      sent.clear();

      handler
        ..onReceiveData({'type': 'finish', 'v': 2})
        ..onReceiveData({'type': 'requestStatus', 'v': 99})
        ..onReceiveData('finish');
      await pumpEventQueue();

      expect(sent, isEmpty);
      expect(handler.engine?.isRunning, isTrue);
    });
  });

  group('TrackingTaskHandler stops by itself', () {
    test('when the shift turns out closed', () async {
      shiftCheck = ShiftCheck.closed;
      transport.handler = (_) => Future.error(_noShift);
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);

      gps.emit(fix());
      await _waitUntil(() => stopServiceCount > 0);

      expect(stoppedReasons(), [StopReason.shiftClosed]);
      expect(statuses().last.state, TrackingState.shiftClosed);
      expect(notifications.last, 'Tu turno terminó');
      expect(stopServiceCount, 1);
    });

    test('when a confirmation says the shift is closed it keeps the final '
        'notice and then stops', () async {
      shiftCheck = ShiftCheck.closed;
      transport.handler = FakeTransport.confirmAllWithShiftClosed;
      createHandler(finalNoticeDuration: const Duration(milliseconds: 30));
      await handler.onStart(_t0, TaskStarter.developer);

      gps.emit(fix());
      await _waitUntil(() => stoppedReasons().isNotEmpty);

      expect(stoppedReasons(), [StopReason.shiftClosed]);
      expect(statuses().last.state, TrackingState.shiftClosed);
      expect(notifications.last, 'Tu turno terminó');
      expect(stopServiceCount, 0);
      await _waitUntil(() => stopServiceCount > 0);
      expect(stopServiceCount, 1);
    });

    test('when the session ends', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);

      callbacks.onSessionEnded(SessionEndReason.deviceNotLinked);
      await _waitUntil(() => stopServiceCount > 0);

      expect(stoppedReasons(), [StopReason.authLost]);
      expect(statuses().last.state, TrackingState.authLost);
      expect(notifications.last, authLostNotificationText);
      expect(gps.hasListener, isFalse);
    });

    test('onDestroy repeats the stop reason instead of ended', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);

      callbacks.onSessionEnded(SessionEndReason.invalidRefreshToken);
      await _waitUntil(() => stopServiceCount > 0);
      await handler.onDestroy(_t0, false);

      expect(stoppedReasons(), [StopReason.authLost, StopReason.authLost]);
    });

    test(
      'keeps the final notice visible before stopping the service',
      () async {
        createHandler(finalNoticeDuration: const Duration(hours: 1));
        await handler.onStart(_t0, TaskStarter.developer);

        callbacks.onSessionEnded(SessionEndReason.deviceNotLinked);
        await _waitUntil(() => stoppedReasons().isNotEmpty);
        await pumpEventQueue();

        expect(notifications.last, authLostNotificationText);
        expect(stopServiceCount, 0);

        await handler.onDestroy(_t0, false);
        await pumpEventQueue();

        expect(stopServiceCount, 0);
        expect(stoppedReasons().last, StopReason.authLost);
      },
    );

    test('stops the service once the final notice time passes', () async {
      createHandler(finalNoticeDuration: const Duration(milliseconds: 30));
      await handler.onStart(_t0, TaskStarter.developer);

      callbacks.onSessionEnded(SessionEndReason.deviceNotLinked);
      await _waitUntil(() => stoppedReasons().isNotEmpty);
      expect(stopServiceCount, 0);
      await _waitUntil(() => stopServiceCount > 0);

      expect(stopServiceCount, 1);
    });

    test(
      'finish after stopping by itself answers stopped with the reason',
      () async {
        createHandler(finalNoticeDuration: const Duration(hours: 1));
        await handler.onStart(_t0, TaskStarter.developer);
        callbacks.onSessionEnded(SessionEndReason.deviceNotLinked);
        await _waitUntil(() => stoppedReasons().isNotEmpty);
        sent.clear();

        handler.onReceiveData(const FinishMessage().toMap());

        expect(stoppedReasons(), [StopReason.authLost]);
        await handler.onDestroy(_t0, false);
      },
    );
  });

  group('TrackingTaskHandler repeat event and destroy', () {
    test('the repeat event refreshes the UI without repeating the same '
        'notification text', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);
      gps.emit(fix());
      await pumpEventQueue();
      expect(notifications.last, 'Compartiendo ubicación · GPS ±8 m');
      notifications.clear();
      sent.clear();

      handler.onRepeatEvent(_t0);
      await pumpEventQueue();

      expect(notifications, isEmpty);
      expect(statuses().single.state, TrackingState.sharing);
    });

    test('the repeat event reports gpsOff in the notification', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);
      gps.serviceEnabled = false;

      handler.onRepeatEvent(_t0);
      await pumpEventQueue();

      expect(notifications.last, 'Enciende el GPS del celular');
    });

    test('onDestroy stops the engine, says ended and disposes', () async {
      createHandler();
      await handler.onStart(_t0, TaskStarter.developer);

      await handler.onDestroy(_t0, false);

      expect(handler.engine, isNull);
      expect(gps.hasListener, isFalse);
      expect(stoppedReasons(), [StopReason.ended]);
      expect(statuses().last.state, TrackingState.stopping);
      expect(disposeCount, 1);
      expect(transport.closeCount, 1);
    });

    test(
      'a state change is sent at once and updates the notification',
      () async {
        createHandler();
        await handler.onStart(_t0, TaskStarter.developer);
        notifications.clear();
        sent.clear();

        gps.emit(fix());
        await pumpEventQueue();

        expect(statuses().map((s) => s.state), contains(TrackingState.sharing));
        expect(notifications, ['Compartiendo ubicación · GPS ±8 m']);
      },
    );

    test('limits status messages without a state change to one per '
        'interval', () async {
      createHandler(statusInterval: const Duration(milliseconds: 100));
      await handler.onStart(_t0, TaskStarter.developer);
      gps.emit(fix());
      await pumpEventQueue();
      sent.clear();

      for (var i = 0; i < 5; i++) {
        gps.emit(
          GpsFix(
            lat: -17.3935,
            lng: -66.157,
            accuracyM: 80,
            timestamp: clock.now(),
          ),
        );
      }
      await pumpEventQueue();
      expect(statuses(), isEmpty);

      clock.advance(const Duration(milliseconds: 100));
      await Future<void>.delayed(const Duration(milliseconds: 150));

      expect(statuses(), hasLength(1));
      expect(statuses().single.discardedInaccurate, 5);
    });
  });
}
