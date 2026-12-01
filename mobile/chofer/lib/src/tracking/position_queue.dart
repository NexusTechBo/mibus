import 'dart:collection';

import 'package:mibus_core/mibus_core.dart';

final class PositionQueue {
  PositionQueue({
    required this.sessionId,
    this.capacity = 720,
    this.maxBatchSize = 100,
    int firstSeq = 1,
  }) : _nextSeq = firstSeq {
    if (capacity < 1) throw RangeError.value(capacity, 'capacity');
    if (maxBatchSize < 1) throw RangeError.value(maxBatchSize, 'maxBatchSize');
  }

  final String sessionId;

  final int capacity;

  final int maxBatchSize;

  final ListQueue<Position> _items = ListQueue<Position>();
  int _nextSeq;
  int _droppedCount = 0;

  int get length => _items.length;

  bool get isEmpty => _items.isEmpty;

  int get droppedCount => _droppedCount;

  List<Position> get pending => List.unmodifiable(_items);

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

  List<Position> nextBatch() => _items.take(maxBatchSize).toList();

  List<Position> acknowledge(int lastSeq) {
    final removed = <Position>[];
    while (_items.isNotEmpty && _items.first.seq <= lastSeq) {
      removed.add(_items.removeFirst());
    }
    return removed;
  }
}
