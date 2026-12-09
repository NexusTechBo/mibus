import 'package:mibus_core/mibus_core.dart';
import 'package:sqlite3/sqlite3.dart';

import '../storage/local_db.dart';

final class QueuedBatch {
  QueuedBatch({required this.sessionId, required List<Position> positions})
    : positions = List.unmodifiable(positions);

  final String sessionId;

  final List<Position> positions;

  int get firstSeq => positions.first.seq;

  int get lastSeq => positions.last.seq;
}

final class SqlitePositionQueue {
  SqlitePositionQueue(
    this._db, {
    required this.driverId,
    required this.sessionId,
    this.capacity = 720,
    this.maxBatchSize = 100,
    this.maxAge = const Duration(hours: 12),
    this._now = DateTime.now,
  }) {
    if (capacity < 1) throw RangeError.value(capacity, 'capacity');
    if (maxBatchSize < 1) throw RangeError.value(maxBatchSize, 'maxBatchSize');
    _nextSeq = _maxSeq(sessionId) + 1;
  }

  final LocalDb _db;
  final DateTime Function() _now;

  final String driverId;

  final String sessionId;

  final int capacity;

  final int maxBatchSize;

  final Duration maxAge;

  late int _nextSeq;
  int _droppedCount = 0;

  Database get _sql => _db.db;

  int get nextSeq => _nextSeq;

  int get droppedCount => _droppedCount;

  int get length =>
      _sql.select(
            'SELECT COUNT(*) AS n FROM positions_queue WHERE driver_id = ?',
            [driverId],
          ).first['n']
          as int;

  bool get isEmpty => _sql.select(
    'SELECT 1 FROM positions_queue WHERE driver_id = ? LIMIT 1',
    [driverId],
  ).isEmpty;

  ({Position position, int dropped}) add({
    required double lat,
    required double lng,
    required double accuracyM,
    required DateTime recordedAt,
    double? speedKmh,
    double? heading,
  }) {
    final position = Position(
      seq: _nextSeq,
      lat: lat,
      lng: lng,
      accuracyM: accuracyM,
      speedKmh: speedKmh,
      heading: heading,
      recordedAt: recordedAt.toUtc(),
    );
    var dropped = 0;
    _transaction(() {
      final overflow = length - capacity + 1;
      if (overflow > 0) {
        _sql.execute(
          'DELETE FROM positions_queue WHERE id IN ('
          'SELECT id FROM positions_queue WHERE driver_id = ? '
          'ORDER BY id LIMIT ?)',
          [driverId, overflow],
        );
        dropped = _sql.updatedRows;
      }
      _sql.execute(
        'INSERT INTO positions_queue(driver_id, session_id, seq, lat, lng, '
        'accuracy_m, speed_kmh, heading, recorded_at_ms) '
        'VALUES(?, ?, ?, ?, ?, ?, ?, ?, ?)',
        [
          driverId,
          sessionId,
          position.seq,
          position.lat,
          position.lng,
          position.accuracyM,
          position.speedKmh,
          position.heading,
          position.recordedAt.millisecondsSinceEpoch,
        ],
      );
    });
    _nextSeq++;
    _droppedCount += dropped;
    return (position: position, dropped: dropped);
  }

  QueuedBatch? nextBatch() {
    final oldest = _sql.select(
      'SELECT session_id FROM positions_queue WHERE driver_id = ? '
      'ORDER BY id LIMIT 1',
      [driverId],
    );
    if (oldest.isEmpty) return null;
    final batchSession = oldest.first['session_id'] as String;
    final rows = _sql.select(
      'SELECT seq, lat, lng, accuracy_m, speed_kmh, heading, recorded_at_ms '
      'FROM positions_queue WHERE driver_id = ? AND session_id = ? '
      'ORDER BY seq LIMIT ?',
      [driverId, batchSession, maxBatchSize],
    );
    return QueuedBatch(
      sessionId: batchSession,
      positions: [for (final row in rows) _toPosition(row)],
    );
  }

  int acknowledge(String batchSessionId, int lastSeq) {
    _sql.execute(
      'DELETE FROM positions_queue '
      'WHERE driver_id = ? AND session_id = ? AND seq <= ?',
      [driverId, batchSessionId, lastSeq],
    );
    return _sql.updatedRows;
  }

  int discard(QueuedBatch batch) {
    _sql.execute(
      'DELETE FROM positions_queue '
      'WHERE driver_id = ? AND session_id = ? AND seq BETWEEN ? AND ?',
      [driverId, batch.sessionId, batch.firstSeq, batch.lastSeq],
    );
    return _sql.updatedRows;
  }

  int purge() {
    final cutoff = _now().toUtc().subtract(maxAge).millisecondsSinceEpoch;
    _sql.execute(
      'DELETE FROM positions_queue WHERE driver_id <> ? OR recorded_at_ms < ?',
      [driverId, cutoff],
    );
    return _sql.updatedRows;
  }

  int clear() => clearDriver(_db, driverId);

  static int pendingFor(LocalDb db, String driverId) =>
      db.db.select(
            'SELECT COUNT(*) AS n FROM positions_queue WHERE driver_id = ?',
            [driverId],
          ).first['n']
          as int;

  static int clearDriver(LocalDb db, String driverId) {
    db.db.execute('DELETE FROM positions_queue WHERE driver_id = ?', [
      driverId,
    ]);
    return db.db.updatedRows;
  }

  int _maxSeq(String session) =>
      _sql.select(
            'SELECT COALESCE(MAX(seq), 0) AS m FROM positions_queue '
            'WHERE session_id = ?',
            [session],
          ).first['m']
          as int;

  void _transaction(void Function() body) {
    _sql.execute('BEGIN IMMEDIATE');
    try {
      body();
      _sql.execute('COMMIT');
    } on Object {
      _sql.execute('ROLLBACK');
      rethrow;
    }
  }

  static Position _toPosition(Row row) => Position(
    seq: row['seq'] as int,
    lat: (row['lat'] as num).toDouble(),
    lng: (row['lng'] as num).toDouble(),
    accuracyM: (row['accuracy_m'] as num).toDouble(),
    speedKmh: (row['speed_kmh'] as num?)?.toDouble(),
    heading: (row['heading'] as num?)?.toDouble(),
    recordedAt: DateTime.fromMillisecondsSinceEpoch(
      row['recorded_at_ms'] as int,
      isUtc: true,
    ),
  );
}
