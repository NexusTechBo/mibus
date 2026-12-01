import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/backoff_policy.dart';
import 'package:mibus_chofer/src/tracking/gps_source.dart';
import 'package:mibus_chofer/src/tracking/position_log.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_chofer/src/tracking/tracking_session.dart';
import 'package:mibus_chofer/src/tracking/tracking_stats.dart';
import 'package:mibus_core/mibus_core.dart';

import 'fakes.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

GpsFix _fix({
  double accuracyM = 8,
  double? speedKmh = 23.4,
  double? heading = 270,
  DateTime? timestamp,
}) => GpsFix(
  lat: -17.3935,
  lng: -66.1570,
  accuracyM: accuracyM,
  speedKmh: speedKmh,
  heading: heading,
  timestamp: timestamp ?? _t0,
);

void main() {
  late FakeGps gps;
  late FakeTransport transport;
  late RecordingLog log;
  late FakeClock clock;
  late List<TrackingStats> emitted;
  late TrackingSession session;

  TrackingSession createSession({
    int queueCapacity = 720,
    Duration gpsRetryDelay = const Duration(milliseconds: 10),
  }) => session = TrackingSession(
    gps: gps,
    transport: transport,
    sessionId: _sessionId,
    log: log,
    gpsRetryDelay: gpsRetryDelay,
    queueCapacity: queueCapacity,
    backoff: const BackoffPolicy(
      minDelay: Duration(hours: 1),
      maxDelay: Duration(hours: 1),
      jitter: 0,
    ),
    random: ConstantRandom(),
    now: clock.now,
    onStats: emitted.add,
  );

  setUp(() {
    gps = FakeGps();
    transport = FakeTransport(name: 'SignalR');
    log = RecordingLog();
    clock = FakeClock(_t0);
    emitted = [];
  });

  tearDown(() => session.stop());

  group('TrackingSession start', () {
    test('starts the stats with the session, transport and log', () {
      createSession();

      expect(session.sessionId, _sessionId);
      expect(session.isRunning, isFalse);
      expect(session.stats.sessionId, _sessionId);
      expect(session.stats.transport, 'SignalR');
      expect(session.stats.startedAt, _t0);
      expect(session.stats.csvPath, '/datos/poc.csv');
    });

    test('reads the GPS every 5 s by default', () {
      createSession().start();

      expect(session.isRunning, isTrue);
      expect(gps.requestedIntervals, [const Duration(seconds: 5)]);
      expect(emitted, isNotEmpty);
      expect(session.gpsInterval, const Duration(seconds: 5));
      expect(session.maxAccuracyM, 50);
    });

    test('ignores a second start', () {
      createSession()
        ..start()
        ..start();

      expect(gps.listenCount, 1);
    });
  });

  group('TrackingSession accuracy filter', () {
    test('discards readings worse than 50 m', () async {
      createSession().start();

      gps.emit(_fix(accuracyM: 50.1));
      gps.emit(_fix(accuracyM: 120));
      await pumpEventQueue();

      expect(transport.batches, isEmpty);
      expect(session.stats.discardedInaccurate, 2);
      expect(session.stats.pending, 0);
      expect(log.rows, isEmpty);
    });

    test('keeps readings of exactly 50 m', () async {
      createSession().start();

      gps.emit(_fix(accuracyM: 50));
      await pumpEventQueue();

      expect(transport.batches.single.positions.single.accuracyM, 50);
      expect(session.stats.discardedInaccurate, 0);
    });
  });

  group('TrackingSession sending', () {
    test('queues an accepted reading and sends it right away', () async {
      createSession().start();

      gps.emit(_fix(timestamp: DateTime(2026, 12, 3, 10, 5, 10)));
      await pumpEventQueue();

      final batch = transport.batches.single;
      expect(batch.sessionId, _sessionId);
      final position = batch.positions.single;
      expect(position.seq, 1);
      expect(position.lat, -17.3935);
      expect(position.lng, -66.1570);
      expect(position.speedKmh, 23.4);
      expect(position.heading, 270);
      expect(position.recordedAt.isUtc, isTrue);
      expect(position.recordedAt, DateTime(2026, 12, 3, 10, 5, 10).toUtc());
    });

    test('sends unknown speed and heading as null', () async {
      createSession().start();

      gps.emit(_fix(speedKmh: null, heading: null));
      await pumpEventQueue();

      final json = transport.batches.single.toJson();
      final position = (json['positions']! as List).single as Map;
      expect(position['speedKmh'], isNull);
      expect(position['heading'], isNull);
    });

    test('counts sent and confirmed positions and logs them', () async {
      createSession().start();

      gps.emit(_fix(timestamp: _t0));
      await pumpEventQueue();
      clock.advance(const Duration(seconds: 5));
      gps.emit(_fix(timestamp: _t0.add(const Duration(seconds: 5))));
      await pumpEventQueue();

      expect(session.stats.sent, 2);
      expect(session.stats.confirmed, 2);
      expect(session.stats.pending, 0);
      expect(session.stats.lastFixAt, _t0.add(const Duration(seconds: 5)));
      expect(log.seqsWith(PositionOutcome.confirmed), [1, 2]);
      expect(log.rows.first.sentAt, _t0);
      expect(log.rows.last.sentAt, _t0.add(const Duration(seconds: 5)));
    });

    test('keeps positions pending while the server is unreachable', () async {
      createSession().start();
      transport.handler = (_) =>
          Future.error(const TransportException('Sin conexión'));

      gps.emit(_fix());
      await pumpEventQueue();
      gps.emit(_fix());
      await pumpEventQueue();

      expect(transport.batches, hasLength(1));
      expect(session.stats.errors, 1);
      expect(session.stats.pending, 2);
      expect(session.stats.confirmed, 0);
      expect(session.stats.lastError, 'Sin conexión · reintento en 3600 s');
      expect(session.stats.lastErrorAt, _t0);
    });

    test('logs and counts a rejected batch, then keeps sending', () async {
      createSession().start();
      var calls = 0;
      transport.handler = (batch) {
        calls++;
        return calls == 1
            ? Future.error(
                const TransportException(
                  '400: lote inválido (sin detalle)',
                  statusCode: 400,
                  rejected: true,
                ),
              )
            : FakeTransport.confirmAll(batch);
      };

      gps.emit(_fix());
      await pumpEventQueue();
      gps.emit(_fix());
      await pumpEventQueue();

      expect(session.stats.rejected, 1);
      expect(session.stats.errors, 1);
      expect(session.stats.confirmed, 1);
      expect(session.stats.pending, 0);
      expect(
        session.stats.lastError,
        '400: lote inválido (sin detalle) · lote descartado (1)',
      );
      expect(log.seqsWith(PositionOutcome.rejected), [1]);
      expect(log.seqsWith(PositionOutcome.confirmed), [2]);
    });

    test('logs positions dropped by a full queue as not confirmed', () async {
      createSession(queueCapacity: 2).start();
      transport.handler = (_) => Completer<PositionBatchResult>().future;

      for (var i = 0; i < 4; i++) {
        gps.emit(_fix());
      }
      await pumpEventQueue();

      expect(session.stats.droppedOverflow, 2);
      expect(session.stats.pending, 2);
      expect(log.seqsWith(PositionOutcome.notConfirmed), [1, 2]);
    });
  });

  group('TrackingSession tick', () {
    test('flushes the log and retries an idle sender', () async {
      createSession().start();

      await session.tick();

      expect(log.flushCount, 1);
    });

    test('restarts the GPS after 30 s without readings', () async {
      createSession().start();
      gps.emit(_fix());
      await pumpEventQueue();

      clock.advance(const Duration(seconds: 30));
      await session.tick();
      expect(gps.listenCount, 1);

      clock.advance(const Duration(seconds: 1));
      await session.tick();

      expect(gps.listenCount, 2);
      expect(session.stats.gpsRestarts, 1);
      expect(session.stats.lastError, 'GPS sin lecturas en 30 s; reiniciando');
    });

    test('restarts a GPS that never gave a reading', () async {
      createSession().start();

      clock.advance(const Duration(seconds: 31));
      await session.tick();

      expect(gps.listenCount, 2);
    });

    test('does nothing after stop', () async {
      createSession().start();
      await session.stop();

      clock.advance(const Duration(minutes: 5));
      await session.tick();

      expect(gps.listenCount, 1);
      expect(log.flushCount, 0);
    });
  });

  group('TrackingSession GPS errors', () {
    test('restarts the GPS stream after an error', () async {
      createSession().start();

      gps.fail('Servicio de ubicación desactivado');
      await pumpEventQueue();
      expect(session.stats.lastError, 'GPS: Servicio de ubicación desactivado');

      await Future<void>.delayed(const Duration(milliseconds: 40));

      expect(gps.listenCount, 2);
      expect(session.stats.gpsRestarts, 1);
    });

    test('restarts the GPS stream when it ends', () async {
      createSession().start();

      await gps.end();
      await Future<void>.delayed(const Duration(milliseconds: 40));

      expect(gps.listenCount, 2);
    });
  });

  group('TrackingSession stop', () {
    test(
      'logs pending positions as not confirmed and closes everything',
      () async {
        createSession().start();
        transport.handler = (_) => Completer<PositionBatchResult>().future;
        gps.emit(_fix());
        gps.emit(_fix());
        await pumpEventQueue();

        await session.stop();

        expect(session.isRunning, isFalse);
        expect(log.seqsWith(PositionOutcome.notConfirmed), [1, 2]);
        expect(log.closed, isTrue);
        expect(transport.closeCount, 1);
        expect(gps.hasListener, isFalse);
      },
    );

    test('ignores readings after stop', () async {
      createSession().start();
      await session.stop();

      expect(gps.hasListener, isFalse);
      expect(transport.batches, isEmpty);
    });

    test('a second stop does nothing', () async {
      createSession().start();
      await session.stop();
      await session.stop();

      expect(transport.closeCount, 1);
    });
  });
}
