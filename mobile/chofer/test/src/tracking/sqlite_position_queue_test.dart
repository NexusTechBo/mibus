import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';
import 'package:mibus_chofer/src/tracking/sqlite_position_queue.dart';

const _sessionA = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';
const _sessionB = '8d1c4b7a-2e5f-4a9b-9c3d-6e0f1a2b3c4d';
const _sessionC = 'a0b1c2d3-e4f5-4a6b-8c7d-9e0f1a2b3c4d';

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

void main() {
  late Directory temp;
  final opened = <LocalDb>[];

  setUp(() => temp = Directory.systemTemp.createTempSync('mibus_queue_'));

  tearDown(() {
    for (final db in opened) {
      try {
        db.close();
      } on Object catch (_) {}
    }
    opened.clear();
    temp.deleteSync(recursive: true);
  });

  LocalDb openDb() {
    final db = LocalDb.open(temp.uri.resolve(LocalDb.fileName).toFilePath());
    opened.add(db);
    return db;
  }

  SqlitePositionQueue queueOn(
    LocalDb db, {
    String driverId = 'driver-1',
    String sessionId = _sessionA,
    int capacity = 720,
    DateTime Function()? now,
  }) => SqlitePositionQueue(
    db,
    driverId: driverId,
    sessionId: sessionId,
    capacity: capacity,
    now: now ?? () => _t0,
  );

  void fill(SqlitePositionQueue queue, int count, {DateTime? from}) {
    final start = from ?? _t0;
    for (var i = 0; i < count; i++) {
      queue.add(
        lat: -17.3935 + i * 0.0001,
        lng: -66.157,
        accuracyM: 8,
        speedKmh: 22.5,
        heading: 90,
        recordedAt: start.add(Duration(seconds: 5 * i)),
      );
    }
  }

  group('SqlitePositionQueue persistence', () {
    test('keeps unconfirmed positions after closing and reopening', () {
      final first = openDb();
      fill(queueOn(first), 3);
      first.close();

      final reopened = openDb();
      final queue = queueOn(reopened, sessionId: _sessionB);
      final batch = queue.nextBatch()!;

      expect(batch.sessionId, _sessionA);
      expect(batch.positions.map((p) => p.seq), [1, 2, 3]);
      final position = batch.positions.first;
      expect(position.lat, -17.3935);
      expect(position.lng, -66.157);
      expect(position.accuracyM, 8);
      expect(position.speedKmh, 22.5);
      expect(position.heading, 90);
      expect(position.recordedAt, _t0);
      expect(position.recordedAt.isUtc, isTrue);
    });

    test('a confirmed batch stays deleted after reopening', () {
      final first = openDb();
      final queue = queueOn(first);
      fill(queue, 5);
      expect(queue.acknowledge(_sessionA, 3), 3);
      first.close();

      final reopened = queueOn(openDb());

      expect(reopened.nextBatch()!.positions.map((p) => p.seq), [4, 5]);
    });

    test('continues the seq of the same session after reopening', () {
      final first = openDb();
      final queue = queueOn(first);
      fill(queue, 4);
      expect(queue.nextSeq, 5);
      first.close();

      final reopened = queueOn(openDb());
      expect(reopened.nextSeq, 5);
      final (:position, dropped: _) = reopened.add(
        lat: -17.39,
        lng: -66.15,
        accuracyM: 6,
        recordedAt: _t0.add(const Duration(minutes: 1)),
      );

      expect(position.seq, 5);
      expect(reopened.nextBatch()!.positions.map((p) => p.seq), [
        1,
        2,
        3,
        4,
        5,
      ]);
    });

    test('a new session starts again at seq 1', () {
      final db = openDb();
      fill(queueOn(db), 4);

      final next = queueOn(db, sessionId: _sessionB);

      expect(next.nextSeq, 1);
    });

    test('stores recordedAt in UTC even when given local time', () {
      final queue = queueOn(openDb());
      final local = DateTime(2026, 12, 3, 10, 5, 10);

      final (:position, dropped: _) = queue.add(
        lat: -17.39,
        lng: -66.15,
        accuracyM: 6,
        recordedAt: local,
      );

      expect(position.recordedAt.isUtc, isTrue);
      expect(position.recordedAt, local.toUtc());
      expect(queue.nextBatch()!.positions.single.recordedAt, local.toUtc());
    });

    test('keeps null speed and heading as null', () {
      final queue = queueOn(openDb());
      queue.add(lat: -17.39, lng: -66.15, accuracyM: 6, recordedAt: _t0);

      final position = queue.nextBatch()!.positions.single;

      expect(position.speedKmh, isNull);
      expect(position.heading, isNull);
    });
  });

  group('SqlitePositionQueue batches', () {
    test('returns null when the queue is empty', () {
      final queue = queueOn(openDb());

      expect(queue.nextBatch(), isNull);
      expect(queue.isEmpty, isTrue);
      expect(queue.length, 0);
    });

    test('limits a batch to 100 positions ordered by seq', () {
      final queue = queueOn(openDb());
      fill(queue, 250);

      final batch = queue.nextBatch()!;

      expect(batch.positions, hasLength(100));
      expect(batch.firstSeq, 1);
      expect(batch.lastSeq, 100);
      expect(queue.length, 250);
    });

    test('sends the oldest session first and then the next one', () {
      final db = openDb();
      final older = queueOn(db);
      fill(older, 2);
      final newer = queueOn(db, sessionId: _sessionB);
      fill(newer, 3, from: _t0.add(const Duration(minutes: 5)));
      final newest = queueOn(db, sessionId: _sessionC);
      fill(newest, 1, from: _t0.add(const Duration(minutes: 10)));

      final first = newest.nextBatch()!;
      expect(first.sessionId, _sessionA);
      expect(first.positions.map((p) => p.seq), [1, 2]);
      newest.acknowledge(first.sessionId, first.lastSeq);

      final second = newest.nextBatch()!;
      expect(second.sessionId, _sessionB);
      expect(second.positions.map((p) => p.seq), [1, 2, 3]);
      newest.acknowledge(second.sessionId, second.lastSeq);

      final third = newest.nextBatch()!;
      expect(third.sessionId, _sessionC);
      expect(third.positions.map((p) => p.seq), [1]);
      newest.acknowledge(third.sessionId, third.lastSeq);

      expect(newest.nextBatch(), isNull);
    });

    test('never mixes two sessions in one batch', () {
      final db = openDb();
      fill(queueOn(db), 30);
      fill(queueOn(db, sessionId: _sessionB), 30);

      final batch = queueOn(db, sessionId: _sessionB).nextBatch()!;

      expect(batch.sessionId, _sessionA);
      expect(batch.positions, hasLength(30));
    });

    test('acknowledge deletes only seq <= lastSeq of that session', () {
      final db = openDb();
      final a = queueOn(db);
      fill(a, 5);
      final b = queueOn(db, sessionId: _sessionB);
      fill(b, 5);

      expect(a.acknowledge(_sessionA, 3), 3);

      expect(a.length, 7);
      expect(a.nextBatch()!.positions.map((p) => p.seq), [4, 5]);
    });

    test('acknowledge with a lastSeq before the queue deletes nothing', () {
      final queue = queueOn(openDb());
      fill(queue, 5);
      queue.acknowledge(_sessionA, 3);

      expect(queue.acknowledge(_sessionA, 2), 0);
      expect(queue.length, 2);
    });

    test('discard deletes exactly the rows of the batch', () {
      final queue = queueOn(openDb());
      fill(queue, 150);
      final batch = queue.nextBatch()!;

      expect(queue.discard(batch), 100);

      expect(queue.length, 50);
      expect(queue.nextBatch()!.firstSeq, 101);
    });
  });

  group('SqlitePositionQueue capacity', () {
    test('keeps at most 720 positions and drops the oldest', () {
      final queue = queueOn(openDb());
      fill(queue, 720);
      expect(queue.length, 720);
      expect(queue.droppedCount, 0);

      final (:position, :dropped) = queue.add(
        lat: -17.39,
        lng: -66.15,
        accuracyM: 6,
        recordedAt: _t0.add(const Duration(hours: 1)),
      );

      expect(dropped, 1);
      expect(position.seq, 721);
      expect(queue.length, 720);
      expect(queue.droppedCount, 1);
      expect(queue.nextBatch()!.firstSeq, 2);
    });

    test('counts every position dropped by the overflow', () {
      final queue = queueOn(openDb());
      fill(queue, 725);

      expect(queue.length, 720);
      expect(queue.droppedCount, 5);
      expect(queue.nextBatch()!.firstSeq, 6);
    });

    test('drops the oldest session first when the cap is shared', () {
      final db = openDb();
      final older = queueOn(db, capacity: 5);
      fill(older, 3);
      final newer = queueOn(db, sessionId: _sessionB, capacity: 5);
      fill(newer, 4);

      expect(newer.length, 5);
      expect(newer.droppedCount, 2);
      final batch = newer.nextBatch()!;
      expect(batch.sessionId, _sessionA);
      expect(batch.positions.map((p) => p.seq), [3]);
    });

    test('the cap counts only the positions of the same driver', () {
      final db = openDb();
      fill(queueOn(db, driverId: 'driver-2', capacity: 3), 3);
      final queue = queueOn(db, sessionId: _sessionB, capacity: 3);
      fill(queue, 3);

      expect(queue.droppedCount, 0);
      expect(SqlitePositionQueue.pendingFor(db, 'driver-2'), 3);
    });

    test('rejects a capacity or batch size below 1', () {
      final db = openDb();

      expect(() => queueOn(db, capacity: 0), throwsRangeError);
      expect(
        () => SqlitePositionQueue(
          db,
          driverId: 'driver-1',
          sessionId: _sessionA,
          maxBatchSize: 0,
        ),
        throwsRangeError,
      );
    });
  });

  group('SqlitePositionQueue drivers', () {
    test('each driver sees only their own positions', () {
      final db = openDb();
      final mine = queueOn(db);
      fill(mine, 2);
      final theirs = queueOn(db, driverId: 'driver-2', sessionId: _sessionB);
      fill(theirs, 3);

      expect(mine.length, 2);
      expect(theirs.length, 3);
      expect(mine.nextBatch()!.sessionId, _sessionA);
      expect(theirs.nextBatch()!.sessionId, _sessionB);
    });

    test('a driver cannot acknowledge or discard another driver positions', () {
      final db = openDb();
      final mine = queueOn(db);
      fill(mine, 3);
      final theirs = queueOn(db, driverId: 'driver-2', sessionId: _sessionC);
      final myBatch = mine.nextBatch()!;

      expect(theirs.acknowledge(_sessionA, 3), 0);
      expect(theirs.discard(myBatch), 0);
      expect(mine.length, 3);
    });

    test('clear deletes only the positions of that driver', () {
      final db = openDb();
      fill(queueOn(db), 2);
      final theirs = queueOn(db, driverId: 'driver-2', sessionId: _sessionB);
      fill(theirs, 3);

      expect(theirs.clear(), 3);

      expect(SqlitePositionQueue.pendingFor(db, 'driver-1'), 2);
      expect(SqlitePositionQueue.pendingFor(db, 'driver-2'), 0);
    });

    test('clearDriver deletes the positions left by a signed out driver', () {
      final db = openDb();
      fill(queueOn(db), 4);

      expect(SqlitePositionQueue.clearDriver(db, 'driver-1'), 4);
      expect(SqlitePositionQueue.pendingFor(db, 'driver-1'), 0);
    });
  });

  group('SqlitePositionQueue purge', () {
    test('deletes positions older than 12 h and keeps the rest', () {
      final now = _t0.add(const Duration(hours: 12, minutes: 1));
      final queue = queueOn(openDb(), now: () => now);
      fill(queue, 1);
      fill(queue, 1, from: _t0.add(const Duration(minutes: 1)));
      fill(queue, 1, from: _t0.add(const Duration(minutes: 2)));

      expect(queue.purge(), 1);

      expect(queue.nextBatch()!.positions.map((p) => p.seq), [2, 3]);
    });

    test('keeps a position exactly 12 h old', () {
      final now = _t0.add(const Duration(hours: 12));
      final queue = queueOn(openDb(), now: () => now);
      fill(queue, 1);

      expect(queue.purge(), 0);
      expect(queue.length, 1);
    });

    test('deletes positions left by other drivers', () {
      final db = openDb();
      fill(queueOn(db, driverId: 'driver-2', sessionId: _sessionB), 3);
      final queue = queueOn(db);
      fill(queue, 2);

      expect(queue.purge(), 3);

      expect(queue.length, 2);
      expect(SqlitePositionQueue.pendingFor(db, 'driver-2'), 0);
    });

    test('purges the old positions that survived a restart', () {
      final first = openDb();
      fill(queueOn(first), 3);
      first.close();

      final later = _t0.add(const Duration(hours: 13));
      final queue = queueOn(openDb(), sessionId: _sessionB, now: () => later);

      expect(queue.purge(), 3);
      expect(queue.isEmpty, isTrue);
    });
  });
}
