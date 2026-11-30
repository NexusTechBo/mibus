import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/position_queue.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

/// Adds [count] positions, 5 s apart, and returns their seq.
List<int> _fill(PositionQueue queue, int count) => [
  for (var i = 0; i < count; i++)
    queue
        .add(
          lat: -17.3935,
          lng: -66.1570,
          accuracyM: 8,
          recordedAt: _t0.add(Duration(seconds: 5 * i)),
        )
        .position
        .seq,
];

void main() {
  group('PositionQueue', () {
    test('uses the documented defaults', () {
      final queue = PositionQueue(sessionId: _sessionId);

      expect(queue.sessionId, _sessionId);
      expect(queue.capacity, 720);
      expect(queue.maxBatchSize, 100);
      expect(queue.isEmpty, isTrue);
      expect(queue.length, 0);
      expect(queue.droppedCount, 0);
      expect(queue.nextBatch(), isEmpty);
    });

    test('rejects a capacity or batch size below one', () {
      expect(
        () => PositionQueue(sessionId: _sessionId, capacity: 0),
        throwsRangeError,
      );
      expect(
        () => PositionQueue(sessionId: _sessionId, maxBatchSize: 0),
        throwsRangeError,
      );
    });

    group('add', () {
      test('assigns an increasing seq starting at 1', () {
        final queue = PositionQueue(sessionId: _sessionId);

        expect(_fill(queue, 5), [1, 2, 3, 4, 5]);
        expect(queue.length, 5);
        expect(queue.isEmpty, isFalse);
      });

      test('starts at firstSeq when given', () {
        final queue = PositionQueue(sessionId: _sessionId, firstSeq: 1842);

        expect(_fill(queue, 2), [1842, 1843]);
      });

      test('keeps seq growing after positions are confirmed', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 3);
        queue.acknowledge(3);

        expect(_fill(queue, 2), [4, 5]);
      });

      test('copies every field and stores the date in UTC', () {
        final queue = PositionQueue(sessionId: _sessionId);
        final local = DateTime(2026, 12, 3, 10, 5, 10);

        final (:position, :dropped) = queue.add(
          lat: -17.3935,
          lng: -66.1570,
          accuracyM: 8.5,
          speedKmh: 23.4,
          heading: 270,
          recordedAt: local,
        );

        expect(dropped, isNull);
        expect(position.lat, -17.3935);
        expect(position.lng, -66.1570);
        expect(position.accuracyM, 8.5);
        expect(position.speedKmh, 23.4);
        expect(position.heading, 270);
        expect(position.recordedAt.isUtc, isTrue);
        expect(position.recordedAt, local.toUtc());
        expect(queue.pending.single, position);
      });

      test('keeps unknown speed and heading as null', () {
        final queue = PositionQueue(sessionId: _sessionId);

        final position = queue
            .add(lat: 0, lng: 0, accuracyM: 5, recordedAt: _t0)
            .position;

        expect(position.speedKmh, isNull);
        expect(position.heading, isNull);
      });
    });

    group('capacity', () {
      test('holds 720 positions by default without dropping', () {
        final queue = PositionQueue(sessionId: _sessionId);

        _fill(queue, 720);

        expect(queue.length, 720);
        expect(queue.droppedCount, 0);
      });

      test('drops the oldest position when full and returns it', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 720);

        final (:position, :dropped) = queue.add(
          lat: 0,
          lng: 0,
          accuracyM: 5,
          recordedAt: _t0,
        );

        expect(position.seq, 721);
        expect(dropped?.seq, 1);
        expect(queue.length, 720);
        expect(queue.droppedCount, 1);
        expect(queue.pending.first.seq, 2);
        expect(queue.pending.last.seq, 721);
      });

      test('counts every dropped position', () {
        final queue = PositionQueue(sessionId: _sessionId, capacity: 3);

        _fill(queue, 10);

        expect(queue.droppedCount, 7);
        expect(queue.pending.map((p) => p.seq), [8, 9, 10]);
      });
    });

    group('nextBatch', () {
      test('returns at most 100 positions, oldest first', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 250);

        final batch = queue.nextBatch();

        expect(batch, hasLength(100));
        expect(batch.first.seq, 1);
        expect(batch.last.seq, 100);
      });

      test('returns every position when fewer than the batch size', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 7);

        expect(queue.nextBatch().map((p) => p.seq), [1, 2, 3, 4, 5, 6, 7]);
      });

      test('keeps the positions queued until confirmed', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 3);

        queue.nextBatch();

        expect(queue.length, 3);
        expect(queue.nextBatch().map((p) => p.seq), [1, 2, 3]);
      });

      test('honours a custom batch size', () {
        final queue = PositionQueue(sessionId: _sessionId, maxBatchSize: 2);
        _fill(queue, 5);

        expect(queue.nextBatch().map((p) => p.seq), [1, 2]);
      });

      test('splits a full queue into batches of 100 as they confirm', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 720);

        final sizes = <int>[];
        while (!queue.isEmpty) {
          final batch = queue.nextBatch();
          sizes.add(batch.length);
          queue.acknowledge(batch.last.seq);
        }

        expect(sizes, [100, 100, 100, 100, 100, 100, 100, 20]);
      });
    });

    group('acknowledge', () {
      test('removes and returns the positions with seq <= lastSeq', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 5);

        final removed = queue.acknowledge(3);

        expect(removed.map((p) => p.seq), [1, 2, 3]);
        expect(queue.pending.map((p) => p.seq), [4, 5]);
      });

      test('empties the queue when lastSeq covers everything', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 5);

        expect(queue.acknowledge(1000), hasLength(5));
        expect(queue.isEmpty, isTrue);
      });

      test('removes nothing when lastSeq is before the first pending', () {
        final queue = PositionQueue(sessionId: _sessionId, firstSeq: 10);
        _fill(queue, 3);

        expect(queue.acknowledge(9), isEmpty);
        expect(queue.length, 3);
      });

      test('removes nothing from an empty queue', () {
        final queue = PositionQueue(sessionId: _sessionId);

        expect(queue.acknowledge(5), isEmpty);
      });

      test('still works by seq after old positions were dropped', () {
        final queue = PositionQueue(sessionId: _sessionId, capacity: 3);
        _fill(queue, 5); // Keeps 3, 4, 5.

        expect(queue.acknowledge(4).map((p) => p.seq), [3, 4]);
        expect(queue.pending.map((p) => p.seq), [5]);
      });

      test('discards a rejected batch by its last seq', () {
        final queue = PositionQueue(sessionId: _sessionId);
        _fill(queue, 150);
        final rejected = queue.nextBatch();

        final discarded = queue.acknowledge(rejected.last.seq);

        expect(discarded, rejected);
        expect(queue.length, 50);
        expect(queue.pending.first.seq, 101);
      });
    });

    test('pending is an unmodifiable copy', () {
      final queue = PositionQueue(sessionId: _sessionId);
      _fill(queue, 2);

      final pending = queue.pending;
      _fill(queue, 1);

      expect(pending, hasLength(2));
      expect(() => pending.removeLast(), throwsUnsupportedError);
    });
  });
}
