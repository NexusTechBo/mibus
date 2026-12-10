import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';

void main() {
  final sentAt = DateTime.utc(2026, 12, 10, 14, 0, 0);

  group('clockSampleFromDateHeader', () {
    test('returns a zero offset when both clocks agree', () {
      final sample = clockSampleFromDateHeader(
        'Thu, 10 Dec 2026 14:00:00 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(seconds: 1)),
      );

      expect(sample!.offset, Duration.zero);
      expect(sample.roundTrip, const Duration(seconds: 1));
    });

    test('returns a negative offset when the phone runs ahead', () {
      final sample = clockSampleFromDateHeader(
        'Thu, 10 Dec 2026 13:59:50 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(milliseconds: 200)),
      );

      expect(sample!.offset, const Duration(seconds: -9, milliseconds: -600));
    });

    test('returns a positive offset when the phone runs behind', () {
      final sample = clockSampleFromDateHeader(
        'Thu, 10 Dec 2026 14:02:00 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(milliseconds: 400)),
      );

      expect(sample!.offset, const Duration(minutes: 2, milliseconds: 300));
    });

    test('accepts local DateTimes by converting them to UTC', () {
      final sample = clockSampleFromDateHeader(
        'Thu, 10 Dec 2026 14:00:00 GMT',
        sentAt: sentAt.toLocal(),
        receivedAt: sentAt.add(const Duration(seconds: 1)).toLocal(),
      );

      expect(sample!.offset, Duration.zero);
    });

    test('returns null without a header', () {
      expect(
        clockSampleFromDateHeader(null, sentAt: sentAt, receivedAt: sentAt),
        isNull,
      );
    });

    test('returns null for a malformed header', () {
      for (final header in ['', 'ayer', '2026-12-10T14:00:00Z']) {
        expect(
          clockSampleFromDateHeader(header, sentAt: sentAt, receivedAt: sentAt),
          isNull,
          reason: header,
        );
      }
    });

    test('returns null when the response arrives before the request', () {
      expect(
        clockSampleFromDateHeader(
          'Thu, 10 Dec 2026 14:00:00 GMT',
          sentAt: sentAt,
          receivedAt: sentAt.subtract(const Duration(seconds: 1)),
        ),
        isNull,
      );
    });
  });

  group('ServerClock', () {
    late DateTime deviceNow;
    late Duration monotonic;
    late ServerClock clock;

    setUp(() {
      deviceNow = DateTime.utc(2026, 12, 10, 14, 0, 10);
      monotonic = const Duration(hours: 1);
      clock = ServerClock(
        deviceNow: () => deviceNow,
        monotonicNow: () => monotonic,
      );
    });

    void advance(Duration elapsed) {
      deviceNow = deviceNow.add(elapsed);
      monotonic += elapsed;
    }

    bool record(String date, Duration roundTrip) => clock.recordDateHeader(
      date,
      sentAt: sentAt,
      receivedAt: sentAt.add(roundTrip),
    );

    test('uses the phone clock until it has a sample', () {
      expect(clock.isSynced, isFalse);
      expect(clock.offset, Duration.zero);
      expect(clock.roundTrip, isNull);
      expect(clock.now(), deviceNow);
    });

    test('corrects now() with the offset of the last sample', () {
      final recorded = clock.recordDateHeader(
        'Thu, 10 Dec 2026 13:59:59 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(seconds: 1)),
      );

      expect(recorded, isTrue);
      expect(clock.isSynced, isTrue);
      expect(clock.offset, const Duration(seconds: -1));
      expect(clock.now(), DateTime.utc(2026, 12, 10, 14, 0, 9));
    });

    test('returns now() in UTC even with a local phone clock', () {
      deviceNow = deviceNow.toLocal();

      expect(clock.now().isUtc, isTrue);
    });

    test('measures the age of a server instant with the correction', () {
      clock.recordDateHeader(
        'Thu, 10 Dec 2026 14:00:05 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(seconds: 1)),
      );

      expect(
        clock.ageOf(DateTime.utc(2026, 12, 10, 14, 0, 10)),
        const Duration(seconds: 5),
      );
    });

    test('never returns a negative age', () {
      expect(clock.ageOf(DateTime.utc(2026, 12, 10, 14, 1, 0)), Duration.zero);
    });

    test('ignores an invalid header and keeps the previous offset', () {
      clock.recordDateHeader(
        'Thu, 10 Dec 2026 14:00:05 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(seconds: 1)),
      );

      final recorded = clock.recordDateHeader(
        'basura',
        sentAt: sentAt,
        receivedAt: sentAt,
      );

      expect(recorded, isFalse);
      expect(clock.offset, const Duration(seconds: 5));
    });

    test('ignores a slow sample once it already has one', () {
      clock.recordDateHeader(
        'Thu, 10 Dec 2026 14:00:05 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(seconds: 1)),
      );

      final recorded = clock.recordDateHeader(
        'Thu, 10 Dec 2026 14:01:00 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(seconds: 8)),
      );

      expect(recorded, isFalse);
      expect(clock.offset, const Duration(seconds: 5));
    });

    test('accepts a slow sample when it has none', () {
      final recorded = clock.recordDateHeader(
        'Thu, 10 Dec 2026 14:00:04 GMT',
        sentAt: sentAt,
        receivedAt: sentAt.add(const Duration(seconds: 8)),
      );

      expect(recorded, isTrue);
      expect(clock.offset, const Duration(seconds: 0, milliseconds: 500));
      expect(clock.roundTrip, const Duration(seconds: 8));
    });

    test('is fresh only after a sample', () {
      expect(clock.isFresh, isFalse);

      record('Thu, 10 Dec 2026 14:00:05 GMT', const Duration(seconds: 1));

      expect(clock.isFresh, isTrue);
    });

    test('keeps the sample with the shortest round trip', () {
      record('Thu, 10 Dec 2026 14:00:05 GMT', const Duration(seconds: 1));

      final slower = record(
        'Thu, 10 Dec 2026 14:00:30 GMT',
        const Duration(seconds: 2),
      );

      expect(slower, isFalse);
      expect(clock.offset, const Duration(seconds: 5));
      expect(clock.roundTrip, const Duration(seconds: 1));

      final faster = record(
        'Thu, 10 Dec 2026 14:00:06 GMT',
        const Duration(milliseconds: 400),
      );

      expect(faster, isTrue);
      expect(clock.offset, const Duration(seconds: 6, milliseconds: 300));
      expect(clock.roundTrip, const Duration(milliseconds: 400));
    });

    test('takes a newer sample that is just as fast', () {
      record('Thu, 10 Dec 2026 14:00:05 GMT', const Duration(seconds: 1));

      final recorded = record(
        'Thu, 10 Dec 2026 14:00:07 GMT',
        const Duration(seconds: 1),
      );

      expect(recorded, isTrue);
      expect(clock.offset, const Duration(seconds: 7));
    });

    test('lets a slower sample replace one older than maxSampleAge', () {
      record('Thu, 10 Dec 2026 14:00:05 GMT', const Duration(seconds: 1));
      advance(const Duration(minutes: 10, seconds: 1));

      expect(clock.isFresh, isFalse);
      final recorded = record(
        'Thu, 10 Dec 2026 14:00:08 GMT',
        const Duration(seconds: 3),
      );

      expect(recorded, isTrue);
      expect(clock.offset, const Duration(seconds: 7));
      expect(clock.isFresh, isTrue);
    });

    test('keeps using an old sample until a new one arrives', () {
      record('Thu, 10 Dec 2026 14:00:05 GMT', const Duration(seconds: 1));
      advance(const Duration(hours: 2));

      expect(clock.isFresh, isFalse);
      expect(clock.offset, const Duration(seconds: 5));
    });

    test('still rejects a sample slower than maxRoundTrip when old', () {
      record('Thu, 10 Dec 2026 14:00:05 GMT', const Duration(seconds: 1));
      advance(const Duration(minutes: 11));

      final recorded = record(
        'Thu, 10 Dec 2026 14:01:00 GMT',
        const Duration(seconds: 6),
      );

      expect(recorded, isFalse);
      expect(clock.offset, const Duration(seconds: 5));
    });

    test('treats a jump of the phone clock as an old sample', () {
      record('Thu, 10 Dec 2026 14:00:05 GMT', const Duration(seconds: 1));
      deviceNow = deviceNow.add(const Duration(hours: 1));
      monotonic += const Duration(seconds: 5);

      expect(clock.isFresh, isFalse);
      final recorded = record(
        'Thu, 10 Dec 2026 15:00:00 GMT',
        const Duration(seconds: 2),
      );

      expect(recorded, isTrue);
      expect(clock.offset, const Duration(hours: 1, milliseconds: -500));
    });
  });
}
