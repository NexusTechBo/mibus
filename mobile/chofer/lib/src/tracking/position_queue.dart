import 'dart:collection';

import 'package:mibus_core/mibus_core.dart';

/// The in-memory queue of positions waiting for the server's confirmation.
///
/// Assigns an increasing `seq` to every position of the session, keeps at
/// most [capacity] positions (dropping the oldest when full) and hands out
/// batches of up to [maxBatchSize] in `seq` order.
final class PositionQueue {
  /// Creates an empty queue for the session [sessionId].
  ///
  /// The first position gets [firstSeq] as its `seq`.
  PositionQueue({
    required this.sessionId,
    this.capacity = 720,
    this.maxBatchSize = 100,
    int firstSeq = 1,
  }) : _nextSeq = firstSeq {
    if (capacity < 1) throw RangeError.value(capacity, 'capacity');
    if (maxBatchSize < 1) throw RangeError.value(maxBatchSize, 'maxBatchSize');
  }

  /// The id of the tracking session the positions belong to.
  final String sessionId;

  /// The maximum number of queued positions (720 = 1 hour at 5 s).
  final int capacity;

  /// The maximum number of positions in a batch.
  final int maxBatchSize;

  final ListQueue<Position> _items = ListQueue<Position>();
  int _nextSeq;
  int _droppedCount = 0;

  /// The number of queued positions.
  int get length => _items.length;

  /// Whether there is nothing to send.
  bool get isEmpty => _items.isEmpty;

  /// How many positions were dropped because the queue was full.
  int get droppedCount => _droppedCount;

  /// The queued positions, oldest first.
  List<Position> get pending => List.unmodifiable(_items);

  /// Adds a position with the next `seq` and returns it.
  ///
  /// If the queue was full, the oldest position is removed and returned as
  /// `dropped`.
  ({Position position, Position? dropped}) add({
    required double lat,
    required double lng,
    required double accuracyM,
    required DateTime recordedAt,
    double? speedKmh,
    double? heading,
  }) {
    final position = Position(
      seq: _nextSeq++,
      lat: lat,
      lng: lng,
      accuracyM: accuracyM,
      speedKmh: speedKmh,
      heading: heading,
      recordedAt: recordedAt.toUtc(),
    );
    Position? dropped;
    if (_items.length >= capacity) {
      dropped = _items.removeFirst();
      _droppedCount++;
    }
    _items.addLast(position);
    return (position: position, dropped: dropped);
  }

  /// The oldest queued positions, at most [maxBatchSize], in `seq` order.
  ///
  /// The positions stay queued until [acknowledge] confirms them.
  List<Position> nextBatch() => _items.take(maxBatchSize).toList();

  /// Removes every position with `seq <= lastSeq` and returns them.
  List<Position> acknowledge(int lastSeq) {
    final removed = <Position>[];
    while (_items.isNotEmpty && _items.first.seq <= lastSeq) {
      removed.add(_items.removeFirst());
    }
    return removed;
  }
}
