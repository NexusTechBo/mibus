import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/poc/pasajero_poc_controller.dart';

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

BusMoved _bus(String busId, DateTime recordedAt, {double lat = -17.39}) =>
    BusMoved(
      busId: busId,
      lineId: pocLine105Id,
      direction: Direction.outbound,
      lat: lat,
      lng: -66.15,
      recordedAt: recordedAt,
    );

final class _ManualFeed implements LiveFeed {
  final busMovedController = StreamController<BusMoved>.broadcast();
  final busRemovedController = StreamController<BusRemoved>.broadcast();
  final snapshotController = StreamController<LineSnapshot>.broadcast();
  final _status = StreamController<LiveFeedStatus>.broadcast();

  @override
  Stream<BusMoved> get busMoved => busMovedController.stream;

  @override
  Stream<BusRemoved> get busRemoved => busRemovedController.stream;

  @override
  Stream<LineSnapshot> get snapshots => snapshotController.stream;

  @override
  Stream<LiveFeedStatus> get statusChanges => _status.stream;

  final connectionFailureController =
      StreamController<ConnectionFailure>.broadcast();

  @override
  Stream<ConnectionFailure> get connectionFailures =>
      connectionFailureController.stream;

  @override
  LiveFeedStatus get status => LiveFeedStatus.connected;

  @override
  int get reconnectCount => 0;

  @override
  Object? get lastError => null;

  @override
  Future<void> connect() async {}

  @override
  Future<void> reconnectNow() async {}

  @override
  Future<void> disconnect() async {}

  @override
  Future<void> joinLine(String lineId, Direction direction) async {}

  @override
  Future<void> leaveLine(String lineId, Direction direction) async {}

  @override
  Future<void> dispose() async {}

  void snapshot(List<BusMoved> buses) => snapshotController.add(
    LineSnapshot(
      lineId: pocLine105Id,
      direction: Direction.outbound,
      buses: buses,
    ),
  );
}

void main() {
  group('PasajeroPocController snapshots', () {
    late _ManualFeed feed;
    late PasajeroPocController controller;

    setUp(() async {
      feed = _ManualFeed();
      controller = PasajeroPocController(feed: feed, now: () => _t0);
      await controller.start();
    });

    tearDown(() => controller.dispose());

    test('an older snapshot does not overwrite a newer BusMoved', () async {
      final newer = _bus('b1', _t0, lat: -17.40);
      feed.busMovedController.add(newer);
      await pumpEventQueue();

      feed.snapshot([
        _bus('b1', _t0.subtract(const Duration(seconds: 10)), lat: -17.30),
      ]);
      await pumpEventQueue();

      expect(controller.buses.single, newer);
    });

    test('a newer snapshot replaces an older position', () async {
      feed.busMovedController.add(
        _bus('b1', _t0.subtract(const Duration(seconds: 10))),
      );
      await pumpEventQueue();

      final fresh = _bus('b1', _t0, lat: -17.41);
      feed.snapshot([fresh]);
      await pumpEventQueue();

      expect(controller.buses.single, fresh);
    });

    test('merges the snapshot with buses already known', () async {
      feed.busMovedController.add(_bus('b1', _t0));
      await pumpEventQueue();

      feed.snapshot([_bus('b2', _t0)]);
      await pumpEventQueue();

      expect(controller.buses.map((bus) => bus.busId), ['b1', 'b2']);
    });

    test('an out-of-order BusMoved is ignored', () async {
      final latest = _bus('b1', _t0);
      feed.snapshot([latest]);
      await pumpEventQueue();

      feed.busMovedController.add(
        _bus('b1', _t0.subtract(const Duration(seconds: 5)), lat: -17.2),
      );
      await pumpEventQueue();

      expect(controller.buses.single, latest);
    });
  });

  group('PasajeroPocController BusRemoved', () {
    late _ManualFeed feed;
    late PasajeroPocController controller;

    BusRemoved removed(
      String busId, {
      Direction direction = Direction.outbound,
      BusRemovedReason? reason = BusRemovedReason.shiftEnded,
    }) => BusRemoved(
      busId: busId,
      lineId: pocLine105Id,
      direction: direction,
      reason: reason,
    );

    setUp(() async {
      feed = _ManualFeed();
      controller = PasajeroPocController(feed: feed, now: () => _t0);
      await controller.start();
      feed.snapshot([_bus('b1', _t0), _bus('b2', _t0)]);
      await pumpEventQueue();
    });

    tearDown(() => controller.dispose());

    test('removes the bus and logs that its shift ended', () async {
      feed.busRemovedController.add(removed('b1'));
      await pumpEventQueue();

      expect(controller.buses.map((bus) => bus.busId), ['b2']);
      expect(controller.log.first.message, 'Bus b1: terminó su turno');
    });

    test('logs a direction change', () async {
      feed.busRemovedController.add(
        removed('b2', reason: BusRemovedReason.directionChanged),
      );
      await pumpEventQueue();

      expect(controller.buses.map((bus) => bus.busId), ['b1']);
      expect(controller.log.first.message, 'Bus b2: cambió de sentido');
    });

    test('removes the bus when the reason is unknown', () async {
      feed.busRemovedController.add(removed('b1', reason: null));
      await pumpEventQueue();

      expect(controller.buses.map((bus) => bus.busId), ['b2']);
      expect(controller.log.first.message, 'Bus b1: salió de la línea');
    });

    test('ignores a removal for the other direction', () async {
      feed.busRemovedController.add(
        removed('b1', direction: Direction.inbound),
      );
      await pumpEventQueue();

      expect(controller.buses, hasLength(2));
    });

    test('ignores a removal of an unknown bus without logging', () async {
      final logLength = controller.log.length;

      feed.busRemovedController.add(removed('b9'));
      await pumpEventQueue();

      expect(controller.buses, hasLength(2));
      expect(controller.log, hasLength(logLength));
    });
  });

  group('PasajeroPocController connection failures', () {
    late _ManualFeed feed;
    late PasajeroPocController controller;

    setUp(() async {
      feed = _ManualFeed();
      controller = PasajeroPocController(feed: feed, now: () => _t0);
      await controller.start();
    });

    tearDown(() => controller.dispose());

    test('logs each failed attempt with its reason and retry delay', () async {
      feed.connectionFailureController.add(
        const ConnectionFailure(
          error: RealtimeException(
            'Tiempo de espera agotado al conectar (15 s)',
          ),
          retryIn: Duration(seconds: 5),
        ),
      );
      await pumpEventQueue();

      expect(
        controller.log.first.message,
        'Intento de conexión falló: Tiempo de espera agotado al conectar '
        '(15 s) · reintento en 5 s',
      );
    });

    test('describes an immediate retry', () {
      expect(
        connectionFailureText(
          const ConnectionFailure(error: 'red caída', retryIn: Duration.zero),
        ),
        'Intento de conexión falló: red caída · reintento inmediato',
      );
    });
  });
}
