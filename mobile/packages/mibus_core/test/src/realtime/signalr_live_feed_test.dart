import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';

import 'fake_realtime_connection.dart';
import 'fixtures.dart';

const _immediate = ReconnectPolicy(
  initialDelays: [],
  steadyDelay: Duration.zero,
);

Map<String, Object?> _busMovedJson({
  String busId = testBus1Id,
  String lineId = testLine105Id,
  String direction = 'Outbound',
  double lat = -17.3935,
  String recordedAt = '2026-12-03T14:05:10.123Z',
}) => {
  'busId': busId,
  'lineId': lineId,
  'direction': direction,
  'lat': lat,
  'lng': -66.1570,
  'speedKmh': 23.4,
  'heading': 270,
  'recordedAt': recordedAt,
};

Map<String, Object?> _busRemovedJson({
  String busId = testBus1Id,
  String lineId = testLine105Id,
  String direction = 'Outbound',
  String reason = 'ShiftEnded',
}) => {
  'busId': busId,
  'lineId': lineId,
  'direction': direction,
  'reason': reason,
};

void main() {
  late FakeRealtimeConnection connection;
  late SignalRLiveFeed feed;
  late List<LiveFeedStatus> statuses;
  late List<LineSnapshot> snapshots;
  late List<BusMoved> moves;
  late List<BusRemoved> removals;
  late List<StreamSubscription<Object?>> subscriptions;
  var created = false;

  SignalRLiveFeed createFeed([ReconnectPolicy policy = _immediate]) {
    feed = SignalRLiveFeed(connection: connection, policy: policy);
    created = true;
    subscriptions = [
      feed.statusChanges.listen(statuses.add),
      feed.snapshots.listen(snapshots.add),
      feed.busMoved.listen(moves.add),
      feed.busRemoved.listen(removals.add),
    ];
    return feed;
  }

  setUp(() {
    connection = FakeRealtimeConnection();
    statuses = [];
    snapshots = [];
    moves = [];
    removals = [];
    subscriptions = [];
    created = false;
    connection.onInvoke = (method, args) async => switch (method) {
      'JoinLine' => [_busMovedJson(direction: args[1] as String)],
      _ => null,
    };
  });

  tearDown(() async {
    for (final subscription in subscriptions) {
      await subscription.cancel();
    }
    if (created) await feed.dispose();
  });

  group('SignalRLiveFeed connection state', () {
    test('starts disconnected, without reconnections or errors', () {
      createFeed();

      expect(feed.status, LiveFeedStatus.disconnected);
      expect(feed.reconnectCount, 0);
      expect(feed.lastError, isNull);
    });

    test('goes through connecting to connected', () async {
      createFeed();

      await feed.connect();
      await pumpEventQueue();

      expect(feed.status, LiveFeedStatus.connected);
      expect(statuses, [LiveFeedStatus.connecting, LiveFeedStatus.connected]);
      expect(connection.startCount, 1);
    });

    test('shows the status labels in Spanish', () {
      expect(LiveFeedStatus.values.map((s) => s.label), [
        'Desconectado',
        'Conectando',
        'Conectado',
        'Reconectando',
      ]);
    });

    test('does not start twice when already connected', () async {
      createFeed();

      await feed.connect();
      await feed.connect();
      await feed.reconnectNow();

      expect(connection.startCount, 1);
    });

    test('ignores connect while the first connection is opening', () async {
      createFeed();
      connection.startGate = Completer<void>();

      final first = feed.connect();
      await feed.connect();
      connection.startGate!.complete();
      await first;

      expect(connection.startCount, 1);
      expect(feed.status, LiveFeedStatus.connected);
    });

    test('disconnect closes the connection and reports disconnected', () async {
      createFeed();
      await feed.connect();

      await feed.disconnect();
      await pumpEventQueue();

      expect(connection.stopCount, 1);
      expect(feed.status, LiveFeedStatus.disconnected);
      expect(statuses.last, LiveFeedStatus.disconnected);
      expect(connection.startCount, 1);
    });

    test('disconnect while connecting closes the new connection', () async {
      createFeed();
      connection.startGate = Completer<void>();

      final connecting = feed.connect();
      await feed.disconnect();
      connection.startGate!.complete();
      await connecting;
      await pumpEventQueue();

      expect(feed.status, LiveFeedStatus.disconnected);
      expect(connection.isConnected, isFalse);
      expect(connection.startCount, 1);
    });

    test('dispose closes the streams and rejects further use', () async {
      createFeed();
      await feed.connect();
      final done = Completer<void>();
      feed.busMoved.listen(null, onDone: done.complete);

      await feed.dispose();

      await done.future.timeout(const Duration(seconds: 1));
      expect(feed.status, LiveFeedStatus.disconnected);
      expect(() => feed.connect(), throwsStateError);
      expect(
        () => feed.joinLine(testLine105Id, Direction.outbound),
        throwsStateError,
      );
      await feed.dispose();
    });
  });

  group('SignalRLiveFeed JoinLine', () {
    test('joins a line requested before connecting once connected', () async {
      createFeed();

      await feed.joinLine(testLine105Id, Direction.outbound);
      expect(connection.invocations, isEmpty);

      await feed.connect();
      await pumpEventQueue();

      expect(connection.callsTo('JoinLine'), [
        [testLine105Id, 'Outbound'],
      ]);
      expect(snapshots, hasLength(1));
    });

    test('applies the snapshot returned by JoinLine', () async {
      createFeed();
      connection.onInvoke = (method, args) async => [
        _busMovedJson(busId: testBus1Id, direction: 'Inbound'),
        _busMovedJson(
          busId: testBus2Id,
          direction: 'Inbound',
          lat: -17.40,
          recordedAt: '2026-12-03T10:05:12.000-04:00',
        ),
      ];
      await feed.connect();

      await feed.joinLine(testLine105Id, Direction.inbound);
      await pumpEventQueue();

      final snapshot = snapshots.single;
      expect(snapshot.lineId, testLine105Id);
      expect(snapshot.direction, Direction.inbound);
      expect(snapshot.buses.map((b) => b.busId), [testBus1Id, testBus2Id]);
      expect(snapshot.buses.last.lat, -17.40);
      expect(
        snapshot.buses.last.recordedAt,
        DateTime.utc(2026, 12, 3, 14, 5, 12),
      );
      expect(() => snapshot.buses.clear(), throwsUnsupportedError);
    });

    test('applies an empty snapshot for a line without buses', () async {
      createFeed();
      connection.onInvoke = (_, _) async => const <Object?>[];
      await feed.connect();

      await feed.joinLine(testLine105Id, Direction.outbound);
      await pumpEventQueue();

      expect(snapshots.single.buses, isEmpty);
    });

    test(
      'throws a FormatException if JoinLine does not return a list',
      () async {
        createFeed();
        connection.onInvoke = (_, _) async => {'busId': testBus1Id};
        await feed.connect();

        await expectLater(
          feed.joinLine(testLine105Id, Direction.outbound),
          throwsFormatException,
        );
        expect(snapshots, isEmpty);
      },
    );

    test('reports a failed JoinLine on joinFailures', () async {
      createFeed();
      final failures = <JoinFailure>[];
      subscriptions.add(feed.joinFailures.listen(failures.add));
      connection.onInvoke = (_, _) async => {'busId': testBus1Id};
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.connect();
      await pumpEventQueue();

      expect(failures.single.lineId, testLine105Id);
      expect(failures.single.direction, Direction.outbound);
      expect(failures.single.error, isFormatException);

      await expectLater(
        feed.joinLine(testLine105Id, Direction.outbound),
        throwsFormatException,
      );
      await pumpEventQueue();
      expect(failures, hasLength(2));
    });

    test('leaveLine calls LeaveLine and stops emitting the line', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      await feed.leaveLine(testLine105Id, Direction.outbound);
      connection.emit('BusMoved', [_busMovedJson()]);
      await pumpEventQueue();

      expect(connection.callsTo('LeaveLine'), [
        [testLine105Id, 'Outbound'],
      ]);
      expect(moves, isEmpty);
    });

    test('leaveLine of a line never joined does not call the hub', () async {
      createFeed();
      await feed.connect();

      await feed.leaveLine(testLine105Id, Direction.inbound);

      expect(connection.callsTo('LeaveLine'), isEmpty);
    });

    test('a failed LeaveLine is recorded, not thrown', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);
      const error = RealtimeException('Falló LeaveLine');
      connection.onInvoke = (_, _) => Future.error(error);

      await feed.leaveLine(testLine105Id, Direction.outbound);

      expect(feed.lastError, error);
    });
  });

  group('SignalRLiveFeed BusMoved', () {
    test('emits BusMoved for a joined line and direction', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusMoved', [_busMovedJson()]);
      await pumpEventQueue();

      expect(moves, [
        BusMoved(
          busId: testBus1Id,
          lineId: testLine105Id,
          direction: Direction.outbound,
          lat: -17.3935,
          lng: -66.1570,
          speedKmh: 23.4,
          heading: 270,
          recordedAt: DateTime.utc(2026, 12, 3, 14, 5, 10, 123),
        ),
      ]);
    });

    test('emits BusMoved with unknown speed and heading', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusMoved', [
        _busMovedJson()
          ..remove('speedKmh')
          ..['heading'] = null,
      ]);
      await pumpEventQueue();

      expect(moves.single.speedKmh, isNull);
      expect(moves.single.heading, isNull);
    });

    test('ignores BusMoved of the other direction or another line', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection
        ..emit('BusMoved', [_busMovedJson(direction: 'Inbound')])
        ..emit('BusMoved', [
          _busMovedJson(lineId: '00000000-0000-0000-0000-000000000999'),
        ]);
      await pumpEventQueue();

      expect(moves, isEmpty);
    });

    test('records a malformed BusMoved without emitting it', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusMoved', [_busMovedJson(direction: 'Norte')]);
      connection.emit('BusMoved', ['no es un objeto']);
      await pumpEventQueue();

      expect(moves, isEmpty);
      expect(feed.lastError, isFormatException);
    });

    test('ignores BusMoved without arguments', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusMoved', const []);
      await pumpEventQueue();

      expect(moves, isEmpty);
      expect(feed.lastError, isNull);
    });
  });

  group('SignalRLiveFeed BusMoved payload', () {
    test('emits the public fields added for the passenger', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusMoved', [
        _busMovedJson()
          ..['internalNumber'] = '12'
          ..['plate'] = '9001XYZ'
          ..['progressM'] = 1830
          ..['routeLengthM'] = 4535
          ..['avgSpeedKmh'] = 18.2
          ..['occupancy'] = 'Seats',
      ]);
      await pumpEventQueue();

      final event = moves.single;
      expect(event.internalNumber, '12');
      expect(event.plate, '9001XYZ');
      expect(event.progressM, 1830);
      expect(event.routeLengthM, 4535);
      expect(event.avgSpeedKmh, 18.2);
      expect(event.occupancy, Occupancy.seats);
    });

    test('emits an old payload without the new fields', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusMoved', [_busMovedJson()]);
      await pumpEventQueue();

      final event = moves.single;
      expect(event.internalNumber, isNull);
      expect(event.plate, isNull);
      expect(event.progressM, isNull);
      expect(event.routeLengthM, isNull);
      expect(event.avgSpeedKmh, isNull);
      expect(event.occupancy, isNull);
    });

    test('accepts old and new payloads in the JoinLine snapshot', () async {
      connection.onInvoke = (method, args) async => switch (method) {
        'JoinLine' => [
          _busMovedJson(),
          _busMovedJson(busId: testBus2Id)
            ..['internalNumber'] = '7'
            ..['occupancy'] = 'Full',
        ],
        _ => null,
      };
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await pumpEventQueue();

      final buses = snapshots.single.buses;
      expect(buses.first.occupancy, isNull);
      expect(buses.last.internalNumber, '7');
      expect(buses.last.occupancy, Occupancy.full);
    });
  });

  group('SignalRLiveFeed BusRemoved', () {
    test('emits BusRemoved for a joined line and direction', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection
        ..emit('BusRemoved', [_busRemovedJson()])
        ..emit('BusRemoved', [
          _busRemovedJson(busId: testBus2Id, reason: 'DirectionChanged'),
        ]);
      await pumpEventQueue();

      expect(removals, const [
        BusRemoved(
          busId: testBus1Id,
          lineId: testLine105Id,
          direction: Direction.outbound,
          reason: BusRemovedReason.shiftEnded,
        ),
        BusRemoved(
          busId: testBus2Id,
          lineId: testLine105Id,
          direction: Direction.outbound,
          reason: BusRemovedReason.directionChanged,
        ),
      ]);
      expect(moves, isEmpty);
    });

    test('ignores BusRemoved of the other direction or another line', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection
        ..emit('BusRemoved', [_busRemovedJson(direction: 'Inbound')])
        ..emit('BusRemoved', [
          _busRemovedJson(lineId: '00000000-0000-0000-0000-000000000999'),
        ]);
      await pumpEventQueue();

      expect(removals, isEmpty);
    });

    test('stops emitting BusRemoved after leaving the line', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.leaveLine(testLine105Id, Direction.outbound);

      connection.emit('BusRemoved', [_busRemovedJson()]);
      await pumpEventQueue();

      expect(removals, isEmpty);
    });

    test('emits BusRemoved with an unknown reason', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusRemoved', [_busRemovedJson(reason: 'Breakdown')]);
      await pumpEventQueue();

      expect(removals, const [
        BusRemoved(
          busId: testBus1Id,
          lineId: testLine105Id,
          direction: Direction.outbound,
        ),
      ]);
      expect(feed.lastError, isNull);
    });

    test('emits BusMoved with an unknown occupancy as null', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusMoved', [_busMovedJson()..['occupancy'] = 'Medium']);
      await pumpEventQueue();

      expect(moves.single.occupancy, isNull);
      expect(feed.lastError, isNull);
    });

    test('records a malformed BusRemoved without emitting it', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection
        ..emit('BusRemoved', [_busRemovedJson(direction: 'Norte')])
        ..emit('BusRemoved', ['no es un objeto']);
      await pumpEventQueue();

      expect(removals, isEmpty);
      expect(feed.lastError, isFormatException);
    });

    test('ignores BusRemoved without arguments', () async {
      createFeed();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('BusRemoved', const []);
      await pumpEventQueue();

      expect(removals, isEmpty);
      expect(feed.lastError, isNull);
    });

    test('dispose closes the BusRemoved stream', () async {
      createFeed();
      final done = Completer<void>();
      feed.busRemoved.listen(null, onDone: done.complete);

      await feed.dispose();

      await done.future.timeout(const Duration(seconds: 1));
    });
  });

  group('SignalRLiveFeed reconnection', () {
    test('reconnects after a drop and calls JoinLine again', () async {
      createFeed();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.joinLine(testLine105Id, Direction.inbound);
      await feed.connect();
      await pumpEventQueue();
      expect(snapshots, hasLength(2));

      connection.drop('socket cerrado');
      await pumpEventQueue();

      expect(connection.startCount, 2);
      expect(feed.status, LiveFeedStatus.connected);
      expect(feed.reconnectCount, 1);
      expect(feed.lastError, 'socket cerrado');
      expect(connection.callsTo('JoinLine'), [
        [testLine105Id, 'Outbound'],
        [testLine105Id, 'Inbound'],
        [testLine105Id, 'Outbound'],
        [testLine105Id, 'Inbound'],
      ]);
      expect(snapshots.map((s) => s.direction), [
        Direction.outbound,
        Direction.inbound,
        Direction.outbound,
        Direction.inbound,
      ]);
    });

    test('reports reconnecting while the connection is down', () async {
      createFeed(
        const ReconnectPolicy(
          initialDelays: [],
          steadyDelay: Duration(hours: 1),
        ),
      );
      await feed.connect();

      connection.drop();
      await pumpEventQueue();

      expect(feed.status, LiveFeedStatus.reconnecting);
      expect(statuses, [
        LiveFeedStatus.connecting,
        LiveFeedStatus.connected,
        LiveFeedStatus.reconnecting,
      ]);
    });

    test('counts every restored connection', () async {
      createFeed();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.connect();

      for (var i = 0; i < 3; i++) {
        connection.drop();
        await pumpEventQueue();
      }

      expect(feed.reconnectCount, 3);
      expect(connection.callsTo('JoinLine'), hasLength(4));
      expect(statuses, [
        LiveFeedStatus.connecting,
        LiveFeedStatus.connected,
        for (var i = 0; i < 3; i++) ...[
          LiveFeedStatus.reconnecting,
          LiveFeedStatus.connected,
        ],
      ]);
    });

    test('does not rejoin a line left before the drop', () async {
      createFeed();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.joinLine(testLine105Id, Direction.inbound);
      await feed.connect();
      await feed.leaveLine(testLine105Id, Direction.inbound);
      connection.invocations.clear();

      connection.drop();
      await pumpEventQueue();

      expect(connection.callsTo('JoinLine'), [
        [testLine105Id, 'Outbound'],
      ]);
    });

    test('keeps rejoining the other lines if one JoinLine fails', () async {
      createFeed();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.joinLine(testLine105Id, Direction.inbound);
      await feed.connect();
      await pumpEventQueue();
      snapshots.clear();
      connection.onInvoke = (method, args) async => args[1] == 'Outbound'
          ? 'no es una lista'
          : [_busMovedJson(direction: 'Inbound')];

      connection.drop();
      await pumpEventQueue();

      expect(feed.status, LiveFeedStatus.connected);
      expect(feed.lastError, isFormatException);
      expect(snapshots.single.direction, Direction.inbound);
    });

    test('retries a failed first connection following the policy', () async {
      createFeed(
        const ReconnectPolicy(
          initialDelays: [Duration.zero, Duration.zero],
          steadyDelay: Duration(hours: 1),
        ),
      );
      const error = RealtimeException('No se pudo conectar al hub');
      connection.startErrors.addAll([error, error, error]);

      await feed.connect();
      await pumpEventQueue();

      expect(connection.startCount, 3);
      expect(feed.status, LiveFeedStatus.connecting);
      expect(statuses, [LiveFeedStatus.connecting]);
      expect(feed.lastError, error);
    });

    test('reconnectNow skips the pending wait', () async {
      createFeed(
        const ReconnectPolicy(
          initialDelays: [Duration(hours: 1)],
          steadyDelay: Duration(hours: 1),
        ),
      );
      connection.startErrors.add(const RealtimeException('sin red'));
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.connect();
      expect(feed.status, LiveFeedStatus.connecting);

      await feed.reconnectNow();
      await pumpEventQueue();

      expect(connection.startCount, 2);
      expect(feed.status, LiveFeedStatus.connected);
      expect(feed.reconnectCount, 0);
      expect(snapshots, hasLength(1));
    });

    test('keeps retrying after a drop until a start succeeds', () async {
      createFeed();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.connect();
      const error = RealtimeException('sin red');
      connection.startErrors.addAll([error, error]);

      connection.drop();
      await pumpEventQueue();

      expect(connection.startCount, 4);
      expect(feed.status, LiveFeedStatus.connected);
      expect(feed.reconnectCount, 1);
      expect(statuses, [
        LiveFeedStatus.connecting,
        LiveFeedStatus.connected,
        LiveFeedStatus.reconnecting,
        LiveFeedStatus.connected,
      ]);
      expect(connection.callsTo('JoinLine'), hasLength(2));
    });

    test('disconnect cancels a pending retry', () async {
      createFeed(
        const ReconnectPolicy(
          initialDelays: [Duration(milliseconds: 20)],
          steadyDelay: Duration(milliseconds: 20),
        ),
      );
      await feed.connect();
      connection.drop();
      await pumpEventQueue();
      expect(feed.status, LiveFeedStatus.reconnecting);

      await feed.disconnect();
      await Future<void>.delayed(const Duration(milliseconds: 60));

      expect(connection.startCount, 1);
      expect(feed.status, LiveFeedStatus.disconnected);
    });

    test('connect after disconnect joins the lines again', () async {
      createFeed();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.connect();
      await feed.disconnect();

      await feed.connect();
      await pumpEventQueue();

      expect(connection.callsTo('JoinLine'), hasLength(2));
      expect(feed.reconnectCount, 1);
      expect(statuses, [
        LiveFeedStatus.connecting,
        LiveFeedStatus.connected,
        LiveFeedStatus.disconnected,
        LiveFeedStatus.reconnecting,
        LiveFeedStatus.connected,
      ]);
    });
  });

  group('SignalRLiveFeed stuck or stopped connections', () {
    test('a start that never completes fails and is retried', () async {
      final gate = Completer<void>();
      connection.startGate = gate;
      feed = SignalRLiveFeed(
        connection: connection,
        policy: const ReconnectPolicy(
          initialDelays: [Duration(milliseconds: 10)],
          steadyDelay: Duration(milliseconds: 10),
        ),
        startTimeout: const Duration(milliseconds: 20),
      );
      created = true;
      final failures = <ConnectionFailure>[];
      subscriptions = [feed.connectionFailures.listen(failures.add)];

      await feed.connect();
      await Future<void>.delayed(Duration.zero);

      expect(failures.single.error, isA<RealtimeException>());
      expect(
        (failures.single.error as RealtimeException).message,
        contains('Tiempo de espera agotado'),
      );
      expect(failures.single.retryIn, const Duration(milliseconds: 10));
      expect(feed.status, LiveFeedStatus.connecting);

      connection.startGate = null;
      await Future<void>.delayed(const Duration(milliseconds: 50));

      expect(connection.startCount, 2);
      expect(feed.status, LiveFeedStatus.connected);
      gate.complete();
    });

    test('reconnectNow after a stuck attempt is not blocked forever', () async {
      connection.startGate = Completer<void>();
      feed = SignalRLiveFeed(
        connection: connection,
        policy: const ReconnectPolicy(
          initialDelays: [],
          steadyDelay: Duration(minutes: 5),
        ),
        startTimeout: const Duration(milliseconds: 20),
      );
      created = true;

      await feed.connect();
      expect(feed.status, LiveFeedStatus.connecting);

      connection.startGate = null;
      await feed.reconnectNow();

      expect(feed.status, LiveFeedStatus.connected);
    });

    test('disconnect followed by reconnectNow connects again', () async {
      createFeed();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.connect();
      expect(feed.status, LiveFeedStatus.connected);

      await feed.disconnect();
      expect(feed.status, LiveFeedStatus.disconnected);

      await feed.reconnectNow();
      await pumpEventQueue();

      expect(feed.status, LiveFeedStatus.connected);
      expect(connection.startCount, 2);
      expect(connection.callsTo('JoinLine'), hasLength(2));
      expect(snapshots, hasLength(2));
    });

    test('reports a lost connection with the delay of the retry', () async {
      createFeed();
      final failures = <ConnectionFailure>[];
      subscriptions.add(feed.connectionFailures.listen(failures.add));
      await feed.connect();

      connection.drop('red caída');
      await pumpEventQueue();

      expect(failures.single.error, 'red caída');
      expect(failures.single.retryIn, Duration.zero);
    });

    test('a requested disconnect reports no failure', () async {
      createFeed();
      final failures = <ConnectionFailure>[];
      subscriptions.add(feed.connectionFailures.listen(failures.add));
      await feed.connect();

      await feed.disconnect();
      await pumpEventQueue();

      expect(failures, isEmpty);
    });
  });

  group('SignalRLiveFeed LineBusMoved', () {
    const route1 = '00000000-0000-0000-0000-0000000000a1';
    const route2 = '00000000-0000-0000-0000-0000000000a2';
    const otherLine = '00000000-0000-0000-0000-000000000230';

    Map<String, Object?> lineMoved({
      String busId = testBus1Id,
      String? routeId,
      String recordedAt = '2026-12-03T14:05:20.000Z',
    }) => {
      'busId': busId,
      'lat': -17.39,
      'lng': -66.15,
      'recordedAt': recordedAt,
      'routeId': ?routeId,
    };

    late List<LineBusMovedEvent> lineMoves;

    void listenLineMoves() {
      lineMoves = [];
      subscriptions.add(feed.lineBusMoved.listen(lineMoves.add));
    }

    test('assigns the event to the only joined line', () async {
      createFeed();
      listenLineMoves();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.inbound);

      connection.emit('LineBusMoved', [lineMoved(busId: testBus2Id)]);
      await pumpEventQueue();

      expect(lineMoves.single.lineId, testLine105Id);
      expect(lineMoves.single.direction, Direction.inbound);
      expect(lineMoves.single.bus.busId, testBus2Id);
      expect(moves, isEmpty);
    });

    test('drops the event when no line is joined', () async {
      createFeed();
      listenLineMoves();
      await feed.connect();

      connection.emit('LineBusMoved', [lineMoved()]);
      await pumpEventQueue();

      expect(lineMoves, isEmpty);
    });

    test('routes by route and bus when several lines are joined', () async {
      connection.onInvoke = (method, args) async => switch (method) {
        'JoinLine' when args[0] == testLine105Id => [
          {..._busMovedJson(direction: args[1] as String), 'routeId': route1},
        ],
        'JoinLine' => [
          {
            ..._busMovedJson(
              busId: testBus2Id,
              lineId: otherLine,
              direction: args[1] as String,
            ),
            'routeId': route2,
          },
        ],
        _ => null,
      };
      createFeed();
      listenLineMoves();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.joinLine(otherLine, Direction.outbound);

      connection
        ..emit('LineBusMoved', [lineMoved(busId: testBus2Id)])
        ..emit('LineBusMoved', [
          lineMoved(
            busId: '00000000-0000-0000-0000-00000000b009',
            routeId: route1,
          ),
        ])
        ..emit('LineBusMoved', [
          lineMoved(busId: '00000000-0000-0000-0000-00000000b010'),
        ]);
      await pumpEventQueue();

      expect(lineMoves.map((e) => (e.lineId, e.bus.busId)), [
        (otherLine, testBus2Id),
        (testLine105Id, '00000000-0000-0000-0000-00000000b009'),
      ]);
    });

    test('does not trust the last group of a bus on another route', () async {
      const route3 = '00000000-0000-0000-0000-0000000000a3';
      connection.onInvoke = (method, args) async => switch (method) {
        'JoinLine' when args[0] == otherLine => [
          {
            ..._busMovedJson(
              busId: testBus2Id,
              lineId: otherLine,
              direction: args[1] as String,
            ),
            'routeId': route2,
          },
        ],
        'JoinLine' => const <Object?>[],
        _ => null,
      };
      createFeed();
      listenLineMoves();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.joinLine(otherLine, Direction.outbound);

      connection
        ..emit('LineBusMoved', [lineMoved(busId: testBus2Id, routeId: route3)])
        ..emit('LineBusMoved', [
          lineMoved(
            busId: '00000000-0000-0000-0000-00000000b011',
            routeId: route3,
          ),
        ])
        ..emit('LineBusMoved', [
          lineMoved(
            busId: testBus2Id,
            routeId: route2,
            recordedAt: '2026-12-03T14:05:30.000Z',
          ),
        ])
        ..emit('LineBusMoved', [
          lineMoved(busId: testBus2Id, recordedAt: '2026-12-03T14:05:40.000Z'),
        ]);
      await pumpEventQueue();

      expect(lineMoves.map((e) => (e.lineId, e.bus.busId, e.bus.routeId)), [
        (otherLine, testBus2Id, route2),
        (otherLine, testBus2Id, null),
      ]);
    });

    test('forgets a line once it is left', () async {
      createFeed();
      listenLineMoves();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);
      await feed.joinLine(otherLine, Direction.outbound);
      await feed.leaveLine(testLine105Id, Direction.outbound);

      connection.emit('LineBusMoved', [lineMoved()]);
      await pumpEventQueue();

      expect(lineMoves.single.lineId, otherLine);
    });

    test('ignores a malformed event', () async {
      createFeed();
      listenLineMoves();
      await feed.connect();
      await feed.joinLine(testLine105Id, Direction.outbound);

      connection.emit('LineBusMoved', [
        {'busId': testBus1Id},
      ]);
      await pumpEventQueue();

      expect(lineMoves, isEmpty);
      expect(feed.lastError, isA<FormatException>());
    });
  });
}
