import 'bus_moved.dart';
import 'direction.dart';

/// The connection state of a [LiveFeed].
enum LiveFeedStatus {
  /// Not connected and not trying to connect.
  disconnected('Desconectado'),

  /// Opening the first connection.
  connecting('Conectando'),

  /// Connected and receiving events.
  connected('Conectado'),

  /// The connection was lost and the feed is retrying.
  reconnecting('Reconectando');

  const LiveFeedStatus(this.label);

  /// The text shown in the UI (es-BO).
  final String label;
}

/// A failed connection attempt (or a lost connection) and the wait before
/// the next attempt.
final class ConnectionFailure {
  /// Creates a failure.
  const ConnectionFailure({required this.error, required this.retryIn});

  /// Why the attempt failed or the connection closed.
  final Object error;

  /// How long until the next attempt.
  final Duration retryIn;
}

/// The buses of a line and direction at the moment of joining it.
///
/// Every snapshot replaces the previous one for the same line and
/// direction.
final class LineSnapshot {
  /// Creates a snapshot.
  LineSnapshot({
    required this.lineId,
    required this.direction,
    required List<BusMoved> buses,
  }) : buses = List.unmodifiable(buses);

  /// The id of the line.
  final String lineId;

  /// The direction.
  final Direction direction;

  /// The last known position of each bus.
  final List<BusMoved> buses;
}

/// A live stream of bus positions for the lines the app is watching.
///
/// The feed remembers the joined lines and joins them again after every
/// reconnection, emitting a fresh [LineSnapshot] each time.
abstract interface class LiveFeed {
  /// The positions broadcast for the joined lines.
  Stream<BusMoved> get busMoved;

  /// The snapshots received when joining a line, including after every
  /// reconnection.
  Stream<LineSnapshot> get snapshots;

  /// The changes of [status].
  Stream<LiveFeedStatus> get statusChanges;

  /// Every failed connection attempt or lost connection, with the delay of
  /// the retry; nothing is emitted for a requested [disconnect].
  Stream<ConnectionFailure> get connectionFailures;

  /// The current connection state.
  LiveFeedStatus get status;

  /// How many times the connection was restored after being lost.
  int get reconnectCount;

  /// The last error seen by the feed, if any.
  Object? get lastError;

  /// Starts connecting and keeps retrying until [disconnect] is called.
  Future<void> connect();

  /// Retries right away, skipping the pending wait, if not connected.
  ///
  /// Does nothing if the connection is open.
  Future<void> reconnectNow();

  /// Closes the connection and stops retrying.
  ///
  /// Joined lines are kept and joined again on the next [connect].
  Future<void> disconnect();

  /// Starts watching [lineId] in [direction].
  ///
  /// The snapshot arrives on [snapshots]. If the feed is not connected, the
  /// line is joined as soon as it connects.
  Future<void> joinLine(String lineId, Direction direction);

  /// Stops watching [lineId] in [direction].
  Future<void> leaveLine(String lineId, Direction direction);

  /// Disconnects and releases the feed. It cannot be used afterwards.
  Future<void> dispose();
}
