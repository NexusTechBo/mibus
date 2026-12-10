import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';
import 'package:mibus_chofer/src/tracking/backoff_policy.dart';
import 'package:mibus_chofer/src/tracking/gps_source.dart';
import 'package:mibus_chofer/src/tracking/position_sender.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_chofer/src/tracking/sqlite_position_queue.dart';
import 'package:mibus_chofer/src/tracking/tracking_engine.dart';
import 'package:mibus_chofer/src/tracking/tracking_notification.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import 'fakes.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

const _fastConfig = TrackingEngineConfig(
  gpsRetryDelay: Duration(milliseconds: 20),
  finishTimeout: Duration(seconds: 2),
  sendTimeout: Duration(seconds: 2),
  backoff: BackoffPolicy(
    minDelay: Duration(milliseconds: 20),
    maxDelay: Duration(milliseconds: 40),
    jitter: 0,
  ),
);

const _offline = TransportException('Sin conexión');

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
  late SqlitePositionQueue queue;
  late FakeGps gps;
  late FakeTransport transport;
  late FakeClock clock;
  late TrackingEngine engine;
  late List<TrackingStatus> statuses;
  late List<StopReason> stops;
  late int verifications;

  TrackingEngine createEngine({
    ShiftVerifier? verifyShift,
    TrackingEngineConfig config = _fastConfig,
  }) => engine = TrackingEngine(
    gps: gps,
    transport: transport,
    queue: queue,
    verifyShift: verifyShift,
    config: config,
    random: ConstantRandom(),
    now: clock.now,
    onStatus: statuses.add,
    onStopped: stops.add,
  );

  ShiftVerifier verifierAnswering(ShiftCheck check) => () async {
    verifications++;
    return check;
  };

  GpsFix fix({
    double accuracyM = 8,
    double? speedKmh = 25,
    double northM = 0,
  }) => GpsFix(
    lat: -17.3935 + northM / 111195,
    lng: -66.157,
    accuracyM: accuracyM,
    speedKmh: speedKmh,
    timestamp: clock.now(),
  );

  Future<void> emit(GpsFix value) async {
    gps.emit(value);
    await pumpEventQueue();
  }

  Future<void> emitMoving(int count) async {
    for (var i = 0; i < count; i++) {
      clock.advance(const Duration(seconds: 5));
      gps.emit(fix(northM: i * 40.0));
    }
    await pumpEventQueue();
  }

  setUp(() {
    db = LocalDb.inMemory();
    queue = SqlitePositionQueue(
      db,
      driverId: 'driver-1',
      sessionId: _sessionId,
      now: () => clock.now(),
    );
    gps = FakeGps();
    transport = FakeTransport();
    clock = FakeClock(_t0);
    statuses = [];
    stops = [];
    verifications = 0;
  });

  tearDown(() async {
    await engine.stop();
    db.close();
  });

  group('TrackingEngine start', () {
    test('starts in starting and listens to the GPS every 5 s', () async {
      createEngine();

      engine.start();

      expect(engine.isRunning, isTrue);
      expect(engine.sessionId, _sessionId);
      expect(gps.requestedIntervals, [const Duration(seconds: 5)]);
      expect(statuses.last.state, TrackingState.starting);
      expect(statuses.last.sessionId, _sessionId);
      expect(statuses.last.startedAt, _t0);
    });

    test('ignores a second start', () async {
      createEngine();

      engine
        ..start()
        ..start();

      expect(gps.listenCount, 1);
    });

    test('purges stale positions and sends the ones left by a previous '
        'session', () async {
      final old = SqlitePositionQueue(
        db,
        driverId: 'driver-1',
        sessionId: '8d1c4b7a-2e5f-4a9b-9c3d-6e0f1a2b3c4d',
      );
      old.add(
        lat: -17.39,
        lng: -66.15,
        accuracyM: 6,
        recordedAt: _t0.subtract(const Duration(hours: 13)),
      );
      old.add(
        lat: -17.39,
        lng: -66.15,
        accuracyM: 6,
        recordedAt: _t0.subtract(const Duration(minutes: 3)),
      );
      createEngine();

      engine.start();
      await pumpEventQueue();

      final batch = transport.batches.single;
      expect(batch.sessionId, old.sessionId);
      expect(batch.positions.map((p) => p.seq), [2]);
      expect(queue.isEmpty, isTrue);
    });
  });

  group('TrackingEngine sharing', () {
    test('enqueues an accurate fix, sends it and reports sharing', () async {
      transport.handler = (batch) async => PositionBatchResult(
        accepted: batch.positions.length,
        duplicates: 0,
        rejected: 0,
        lastSeq: batch.positions.last.seq,
        progress: BusProgress(
          tripId: 'trip-1',
          progressM: 6200,
          routeLengthM: 10000,
          recordedAt: _t0,
        ),
      );
      createEngine();
      engine.start();

      await emit(fix(accuracyM: 7.6));

      final status = engine.status;
      expect(transport.batches.single.positions.single.seq, 1);
      expect(status.state, TrackingState.sharing);
      expect(status.enqueued, 1);
      expect(status.confirmed, 1);
      expect(status.pending, 0);
      expect(status.lastFixAt, _t0);
      expect(status.lastAccuracyM, 7.6);
      expect(status.lastConfirmedAt, _t0);
      expect(status.progress?.progressM, 6200);
    });

    test('skips fixes while stopped and keeps the heartbeat', () async {
      createEngine();
      engine.start();

      await emit(fix(speedKmh: null));
      for (var i = 0; i < 6; i++) {
        clock.advance(const Duration(seconds: 5));
        await emit(fix(speedKmh: null));
      }

      expect(engine.status.enqueued, 2);
      expect(transport.batches.map((b) => b.positions.single.seq), [1, 2]);
    });

    test(
      'sendNow sends the next fix without waiting for the heartbeat',
      () async {
        createEngine();
        engine.start();
        await emit(fix(speedKmh: null));
        clock.advance(const Duration(seconds: 5));
        await emit(fix(speedKmh: null));
        expect(transport.batches, hasLength(1));

        engine.sendNow();
        clock.advance(const Duration(seconds: 5));
        await emit(fix(speedKmh: null));

        expect(engine.status.enqueued, 2);
        expect(transport.batches.map((b) => b.positions.single.seq), [1, 2]);

        clock.advance(const Duration(seconds: 5));
        await emit(fix(speedKmh: null));

        expect(engine.status.enqueued, 2);
      },
    );

    test('sendNow does nothing once the engine stopped', () async {
      createEngine();
      engine.start();
      await engine.finish();

      engine.sendNow();
      await emit(fix());

      expect(engine.status.enqueued, 0);
    });

    test('counts and discards inaccurate fixes', () async {
      createEngine();
      engine.start();

      await emit(fix(accuracyM: 80));

      expect(engine.status.discardedInaccurate, 1);
      expect(engine.status.enqueued, 0);
      expect(engine.status.lastFixAt, isNull);
      expect(transport.batches, isEmpty);
    });

    test('ignores an older progress of the same trip', () async {
      final answers = [
        BusProgress(
          tripId: 'trip-1',
          progressM: 6200,
          routeLengthM: 10000,
          recordedAt: _t0.add(const Duration(seconds: 10)),
        ),
        BusProgress(
          tripId: 'trip-1',
          progressM: 5000,
          routeLengthM: 10000,
          recordedAt: _t0,
        ),
      ];
      transport.handler = (batch) async => PositionBatchResult(
        accepted: 1,
        duplicates: 0,
        rejected: 0,
        lastSeq: batch.positions.last.seq,
        progress: answers.removeAt(0),
      );
      createEngine();
      engine.start();

      await emit(fix());
      clock.advance(const Duration(seconds: 5));
      await emit(fix(northM: 50));

      expect(transport.batches, hasLength(2));
      expect(engine.status.progress?.progressM, 6200);
    });
  });

  group('TrackingEngine live data from the confirmations', () {
    BusNeighbors neighborsWithAhead(String internalNumber) => BusNeighbors(
      ahead: BusNeighbor(
        busId: 'bus-ahead',
        internalNumber: internalNumber,
        gapM: 800,
        gapMinutes: 3,
      ),
      behind: null,
      computedAt: _t0,
    );

    BusProgress progressOf(String tripId, int meters, DateTime at) =>
        BusProgress(
          tripId: tripId,
          progressM: meters,
          routeLengthM: 10000,
          recordedAt: at,
        );

    Future<void> answerInOrder(
      List<(BusNeighbors?, BusProgress?)> answers,
    ) async {
      transport.handler = (batch) async {
        final (neighbors, progress) = answers.removeAt(0);
        return PositionBatchResult(
          accepted: 1,
          duplicates: 0,
          rejected: 0,
          lastSeq: batch.positions.last.seq,
          neighbors: neighbors,
          progress: progress,
        );
      };
      createEngine();
      engine.start();
      final count = answers.length;
      for (var i = 0; i < count; i++) {
        clock.advance(const Duration(seconds: 5));
        await emit(fix(northM: i * 50.0));
      }
    }

    test('neighbors and progress go back to null when the server sends '
        'null', () async {
      await answerInOrder([
        (neighborsWithAhead('08'), progressOf('trip-1', 6200, _t0)),
        (null, null),
      ]);

      expect(transport.batches, hasLength(2));
      expect(engine.status.neighbors, isNull);
      expect(engine.status.progress, isNull);
    });

    test('keeps the newest neighbors of each confirmation', () async {
      await answerInOrder([
        (neighborsWithAhead('08'), null),
        (neighborsWithAhead('12'), null),
      ]);

      expect(engine.status.neighbors?.ahead?.internalNumber, '12');
    });

    test('accepts a progress of another trip only when it is newer', () async {
      final later = _t0.add(const Duration(seconds: 30));
      await answerInOrder([
        (null, progressOf('trip-1', 6200, later)),
        (null, progressOf('trip-2', 100, _t0)),
        (
          null,
          progressOf('trip-2', 300, later.add(const Duration(seconds: 1))),
        ),
      ]);

      expect(engine.status.progress?.tripId, 'trip-2');
      expect(engine.status.progress?.progressM, 300);
    });
  });

  group('nextProgress', () {
    BusProgress at(String tripId, int seconds) => BusProgress(
      tripId: tripId,
      progressM: seconds,
      routeLengthM: 10000,
      recordedAt: _t0.add(Duration(seconds: seconds)),
    );

    test('takes the incoming one when there is none yet', () {
      expect(nextProgress(null, at('a', 1))?.progressM, 1);
    });

    test('null from the server clears it', () {
      expect(nextProgress(at('a', 1), null), isNull);
    });

    test('same trip: drops an older one and takes a newer or equal one', () {
      expect(nextProgress(at('a', 5), at('a', 3))?.progressM, 5);
      expect(nextProgress(at('a', 5), at('a', 5))?.progressM, 5);
      expect(nextProgress(at('a', 5), at('a', 9))?.progressM, 9);
    });

    test('another trip: only a strictly newer one replaces it', () {
      expect(nextProgress(at('a', 5), at('b', 3))?.tripId, 'a');
      expect(nextProgress(at('a', 5), at('b', 5))?.tripId, 'a');
      expect(nextProgress(at('a', 5), at('b', 6))?.tripId, 'b');
    });
  });

  group('TrackingEngine GPS watchdog', () {
    test('restarts the GPS after 30 s without readings', () async {
      createEngine();
      engine.start();

      clock.advance(const Duration(seconds: 31));
      await engine.tick();

      expect(gps.listenCount, 2);
      expect(engine.status.gpsRestarts, 1);
      expect(engine.status.lastError, contains('GPS sin lecturas'));
    });

    test('does not restart while readings keep arriving', () async {
      createEngine();
      engine.start();

      for (var i = 0; i < 10; i++) {
        clock.advance(const Duration(seconds: 5));
        await emit(fix(northM: i * 40.0));
        await engine.tick();
      }

      expect(gps.listenCount, 1);
      expect(engine.status.gpsRestarts, 0);
    });

    test('counts the 30 s from the last reading', () async {
      createEngine();
      engine.start();
      clock.advance(const Duration(seconds: 20));
      await emit(fix());

      clock.advance(const Duration(seconds: 25));
      await engine.tick();
      expect(gps.listenCount, 1);

      clock.advance(const Duration(seconds: 6));
      await engine.tick();
      expect(gps.listenCount, 2);
    });

    test('a restarted GPS goes back to sharing with the next fix', () async {
      createEngine();
      engine.start();
      clock.advance(const Duration(seconds: 31));
      await engine.tick();
      expect(engine.status.state, TrackingState.gpsWeak);

      await emit(fix());

      expect(engine.status.state, TrackingState.sharing);
      expect(gps.hasListener, isTrue);
    });

    test('resubscribes after the GPS stream ends', () async {
      createEngine();
      engine.start();

      await gps.end();
      await _waitUntil(() => gps.listenCount == 2);

      expect(engine.status.gpsRestarts, 1);
    });

    test('resubscribes after a GPS error and records it', () async {
      createEngine();
      engine.start();

      gps.fail(StateError('sin satélites'));
      await pumpEventQueue();
      expect(engine.status.lastError, contains('GPS'));
      await _waitUntil(() => gps.listenCount == 2);
    });
  });

  group('TrackingEngine GPS off', () {
    test('reports gpsOff when the location service is disabled', () async {
      createEngine();
      engine.start();
      await emit(fix());

      gps.serviceEnabled = false;
      await engine.tick();

      expect(engine.status.state, TrackingState.gpsOff);
    });

    test('reports gpsOff as soon as the stream says so and retries', () async {
      createEngine();
      engine.start();

      gps.fail(const GpsServiceDisabledException());
      await pumpEventQueue();

      expect(engine.status.state, TrackingState.gpsOff);
      await _waitUntil(() => gps.listenCount == 2);
    });

    test('leaves gpsOff with the next fix', () async {
      createEngine();
      engine.start();
      gps.fail(const GpsServiceDisabledException());
      await _waitUntil(() => gps.listenCount == 2);

      await emit(fix());

      expect(engine.status.state, TrackingState.sharing);
    });

    test('leaves gpsOff when the service is enabled again', () async {
      createEngine();
      engine.start();
      await emit(fix());
      gps.serviceEnabled = false;
      await engine.tick();

      gps.serviceEnabled = true;
      await engine.tick();

      expect(engine.status.state, TrackingState.sharing);
    });
  });

  group('TrackingEngine weak GPS', () {
    test('reports gpsWeak after 60 s of inaccurate fixes', () async {
      createEngine();
      engine.start();

      await emit(fix(accuracyM: 900));
      for (var i = 0; i < 11; i++) {
        clock.advance(const Duration(seconds: 5));
        await emit(fix(accuracyM: 900));
      }
      expect(engine.status.state, TrackingState.starting);

      clock.advance(const Duration(seconds: 5));
      await emit(fix(accuracyM: 900));

      expect(engine.status.state, TrackingState.gpsWeak);
      expect(engine.status.discardedInaccurate, 13);
    });

    test('an accurate fix clears gpsWeak', () async {
      createEngine();
      engine.start();
      await emit(fix());
      await emit(fix(accuracyM: 900));
      clock.advance(const Duration(seconds: 61));
      await emit(fix(accuracyM: 900));
      expect(engine.status.state, TrackingState.gpsWeak);

      await emit(fix(accuracyM: 12));

      expect(engine.status.state, TrackingState.sharing);
    });

    test('a few inaccurate fixes do not change the state', () async {
      createEngine();
      engine.start();
      await emit(fix());

      clock.advance(const Duration(seconds: 5));
      await emit(fix(accuracyM: 70));
      clock.advance(const Duration(seconds: 5));
      await emit(fix(accuracyM: 70));

      expect(engine.status.state, TrackingState.sharing);
    });
  });

  group('TrackingEngine without network', () {
    test('keeps the positions, reports offline and empties the queue in '
        'batches when the network is back', () async {
      var online = false;
      final sentOnline = <PositionBatch>[];
      transport.handler = (batch) {
        if (!online) return Future.error(_offline);
        sentOnline.add(batch);
        return FakeTransport.confirmAll(batch);
      };
      createEngine();
      engine.start();

      await emitMoving(150);

      expect(engine.status.state, TrackingState.offline);
      expect(engine.status.enqueued, 150);
      expect(engine.status.pending, 150);
      expect(engine.status.confirmed, 0);
      expect(engine.status.lastError, contains('Sin conexión'));
      expect(queue.length, 150);

      online = true;
      await _waitUntil(() => queue.isEmpty);
      await pumpEventQueue();

      expect(sentOnline.map((b) => b.positions.length), [100, 50]);
      expect(sentOnline.map((b) => b.positions.first.seq), [1, 101]);
      expect(engine.status.confirmed, 150);
      expect(engine.status.pending, 0);
      expect(engine.status.state, TrackingState.sharing);
    });

    test('a rejected batch is counted as invalid', () async {
      final answers = <Future<PositionBatchResult> Function(PositionBatch)>[
        (_) => Future.error(
          const TransportException('Lote inválido', rejected: true),
        ),
      ];
      transport.handler = (batch) => answers.isEmpty
          ? FakeTransport.confirmAll(batch)
          : answers.removeAt(0)(batch);
      createEngine();
      engine.start();

      await emit(fix());

      expect(engine.status.discardedInvalid, 1);
      expect(engine.status.lastError, contains('lote descartado'));
      expect(queue.isEmpty, isTrue);
    });
  });

  group('TrackingEngine shift checks', () {
    test('ends in shiftClosed when a confirmation says the shift is closed '
        'and the check agrees', () async {
      transport.handler = FakeTransport.confirmAllWithShiftClosed;
      createEngine(verifyShift: verifierAnswering(ShiftCheck.closed));
      engine.start();

      await emit(fix());
      await _waitUntil(() => stops.isNotEmpty);

      expect(verifications, 1);
      expect(stops, [StopReason.shiftClosed]);
      expect(engine.status.state, TrackingState.shiftClosed);
      expect(statuses.last.state, TrackingState.shiftClosed);
      expect(trackingNotificationText(engine.status), 'Tu turno terminó');
      expect(engine.isRunning, isFalse);
      expect(gps.hasListener, isFalse);
      expect(queue.isEmpty, isTrue);
    });

    test('keeps sharing when a confirmation says shiftClosed but the shift '
        'is active', () async {
      transport.handler = FakeTransport.confirmAllWithShiftClosed;
      createEngine(verifyShift: verifierAnswering(ShiftCheck.active));
      engine.start();

      await emit(fix());
      await pumpEventQueue();

      expect(verifications, 1);
      expect(stops, isEmpty);
      expect(engine.status.state, TrackingState.sharing);
    });

    test('stops and clears the queue when the server sees no shift and the '
        'shift is closed', () async {
      transport.handler = (_) => Future.error(_noShift);
      createEngine(verifyShift: verifierAnswering(ShiftCheck.closed));
      engine.start();

      await emit(fix());
      await _waitUntil(() => stops.isNotEmpty);

      expect(stops, [StopReason.shiftClosed]);
      expect(engine.status.state, TrackingState.shiftClosed);
      expect(engine.isRunning, isFalse);
      expect(gps.hasListener, isFalse);
      expect(queue.isEmpty, isTrue);
      expect(transport.closeCount, 1);
    });

    test(
      'keeps sharing when the server sees no shift but it is active',
      () async {
        var calls = 0;
        transport.handler = (batch) {
          calls++;
          return calls == 1
              ? Future.error(_noShift)
              : FakeTransport.confirmAll(batch);
        };
        createEngine(verifyShift: verifierAnswering(ShiftCheck.active));
        engine.start();

        await emit(fix());
        clock.advance(const Duration(seconds: 5));
        await emit(fix(northM: 50));

        expect(verifications, 1);
        expect(stops, isEmpty);
        expect(engine.isRunning, isTrue);
        expect(engine.status.discardedNoShift, 1);
        expect(engine.status.confirmed, 1);
        expect(engine.status.state, TrackingState.sharing);
      },
    );

    test('reports offline when the server keeps not seeing an active '
        'shift', () async {
      transport.handler = (batch) => Future.error(_noShift);
      createEngine(verifyShift: verifierAnswering(ShiftCheck.active));
      engine.start();

      await emit(fix());
      clock.advance(const Duration(seconds: 5));
      await emit(fix(northM: 50));

      expect(verifications, greaterThanOrEqualTo(2));
      expect(engine.status.state, TrackingState.offline);
      expect(engine.status.lastError, contains('no ve tu turno'));
      expect(stops, isEmpty);
    });

    test('verifyShift stops the engine when the shift is closed', () async {
      createEngine(verifyShift: verifierAnswering(ShiftCheck.closed));
      engine.start();

      await engine.verifyShift();

      expect(stops, [StopReason.shiftClosed]);
      expect(engine.isRunning, isFalse);
    });

    test('verifyShift keeps going when active or unknown', () async {
      createEngine(verifyShift: verifierAnswering(ShiftCheck.unknown));
      engine.start();

      await engine.verifyShift();

      expect(verifications, 1);
      expect(stops, isEmpty);
      expect(engine.isRunning, isTrue);
    });

    test('verifyShift ignores a verifier that fails', () async {
      createEngine(verifyShift: () => Future.error(StateError('sin red')));
      engine.start();

      await engine.verifyShift();

      expect(engine.isRunning, isTrue);
    });
  });

  group('TrackingEngine finish', () {
    test('stops the GPS, sends what is left and reports ended', () async {
      final gate = Completer<void>();
      transport.handler = (batch) async {
        await gate.future;
        return FakeTransport.confirmAll(batch);
      };
      createEngine();
      engine.start();
      await emitMoving(3);

      final finishing = engine.finish();
      await pumpEventQueue();
      expect(engine.status.state, TrackingState.stopping);
      expect(gps.hasListener, isFalse);
      gate.complete();

      expect(await finishing, isTrue);
      expect(queue.isEmpty, isTrue);
      expect(stops, [StopReason.ended]);
      expect(engine.isRunning, isFalse);
      expect(transport.closeCount, 1);
    });

    test('returns false and keeps the queue when it cannot send', () async {
      transport.handler = (_) => Future.error(_offline);
      createEngine(
        config: const TrackingEngineConfig(
          finishTimeout: Duration(milliseconds: 150),
          backoff: BackoffPolicy(
            minDelay: Duration(milliseconds: 20),
            maxDelay: Duration(milliseconds: 40),
            jitter: 0,
          ),
        ),
      );
      engine.start();
      await emitMoving(2);

      expect(await engine.finish(), isFalse);
      expect(queue.length, 2);
      expect(stops, [StopReason.ended]);
    });

    test('ignores fixes that arrive while stopping', () async {
      transport.handler = (_) => Completer<PositionBatchResult>().future;
      createEngine(
        config: const TrackingEngineConfig(
          finishTimeout: Duration(milliseconds: 50),
        ),
      );
      engine.start();
      await emitMoving(1);

      final finishing = engine.finish();
      await pumpEventQueue();
      clock.advance(const Duration(seconds: 5));
      gps.emit(fix(northM: 80));
      await finishing;

      expect(engine.status.enqueued, 1);
      expect(queue.length, 1);
    });

    test('markAuthLost stops and reports authLost', () async {
      createEngine();
      engine.start();

      await engine.markAuthLost();

      expect(engine.status.state, TrackingState.authLost);
      expect(stops, [StopReason.authLost]);
      expect(gps.hasListener, isFalse);
      expect(engine.isRunning, isFalse);
    });

    test('reports the stop only once', () async {
      createEngine();
      engine.start();

      await engine.markAuthLost();
      await engine.finish();
      await engine.markAuthLost();

      expect(stops, [StopReason.authLost]);
    });

    test('stop leaves a terminal stopping state', () async {
      createEngine();
      engine.start();
      await emit(fix());

      await engine.stop();

      expect(engine.status.state, TrackingState.stopping);
      expect(statuses.last.state, TrackingState.stopping);
    });

    test('a stopped engine does not start again', () async {
      createEngine();
      engine.start();
      await engine.stop();

      engine.start();

      expect(engine.isRunning, isFalse);
      expect(gps.listenCount, 1);
    });
  });

  group('TrackingEngine state priority', () {
    test('gpsOff wins over offline', () async {
      transport.handler = (_) => Future.error(_offline);
      createEngine();
      engine.start();
      await emit(fix());
      expect(engine.status.state, TrackingState.offline);

      gps.serviceEnabled = false;
      await engine.tick();

      expect(engine.status.state, TrackingState.gpsOff);
    });

    test('gpsWeak wins over offline', () async {
      transport.handler = (_) => Future.error(_offline);
      createEngine();
      engine.start();
      await emit(fix());
      await emit(fix(accuracyM: 900));
      clock.advance(const Duration(seconds: 61));
      await emit(fix(accuracyM: 900));

      expect(engine.status.state, TrackingState.gpsWeak);
    });

    test('gpsOff wins over gpsWeak', () async {
      createEngine();
      engine.start();
      await emit(fix(accuracyM: 900));
      clock.advance(const Duration(seconds: 61));
      await emit(fix(accuracyM: 900));
      expect(engine.status.state, TrackingState.gpsWeak);

      gps.serviceEnabled = false;
      await engine.tick();

      expect(engine.status.state, TrackingState.gpsOff);
    });

    test('a terminal state wins over gpsOff', () async {
      createEngine();
      engine.start();
      gps.serviceEnabled = false;
      await engine.tick();
      expect(engine.status.state, TrackingState.gpsOff);

      await engine.markAuthLost();

      expect(engine.status.state, TrackingState.authLost);
    });

    test('stopping wins over offline', () async {
      transport.handler = (_) => Future.error(_offline);
      createEngine(
        config: const TrackingEngineConfig(
          finishTimeout: Duration(milliseconds: 100),
        ),
      );
      engine.start();
      await emit(fix());
      expect(engine.status.state, TrackingState.offline);

      final finishing = engine.finish();
      await pumpEventQueue();

      expect(engine.status.state, TrackingState.stopping);
      await finishing;
    });

    test('offline wins over starting', () async {
      transport.handler = (_) => Future.error(_offline);
      final old = SqlitePositionQueue(
        db,
        driverId: 'driver-1',
        sessionId: '8d1c4b7a-2e5f-4a9b-9c3d-6e0f1a2b3c4d',
      );
      old.add(lat: -17.39, lng: -66.15, accuracyM: 6, recordedAt: _t0);
      createEngine();

      engine.start();
      await pumpEventQueue();

      expect(engine.status.lastFixAt, isNull);
      expect(engine.status.state, TrackingState.offline);
    });
  });
}
