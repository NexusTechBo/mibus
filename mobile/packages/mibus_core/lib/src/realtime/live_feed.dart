import 'bus_moved.dart';
import 'bus_removed.dart';
import 'direction.dart';
import 'line_bus_moved.dart';

enum LiveFeedStatus {
  disconnected('Desconectado'),

  connecting('Conectando'),

  connected('Conectado'),

  reconnecting('Reconectando');

  const LiveFeedStatus(this.label);

  final String label;
}

final class ConnectionFailure {
  const ConnectionFailure({required this.error, required this.retryIn});

  final Object error;

  final Duration retryIn;
}

final class JoinFailure {
  const JoinFailure({
    required this.lineId,
    required this.direction,
    required this.error,
  });

  final String lineId;

  final Direction direction;

  final Object error;
}

final class LineSnapshot {
  LineSnapshot({
    required this.lineId,
    required this.direction,
    required List<BusMoved> buses,
  }) : buses = List.unmodifiable(buses);

  final String lineId;

  final Direction direction;

  final List<BusMoved> buses;
}

abstract interface class LiveFeed {
  Stream<BusMoved> get busMoved;

  Stream<LineBusMovedEvent> get lineBusMoved;

  Stream<BusRemoved> get busRemoved;

  Stream<LineSnapshot> get snapshots;

  Stream<LiveFeedStatus> get statusChanges;

  Stream<ConnectionFailure> get connectionFailures;

  Stream<JoinFailure> get joinFailures;

  LiveFeedStatus get status;

  int get reconnectCount;

  Object? get lastError;

  Future<void> connect();

  Future<void> reconnectNow();

  Future<void> disconnect();

  Future<void> joinLine(String lineId, Direction direction);

  Future<void> leaveLine(String lineId, Direction direction);

  Future<void> dispose();
}
