import 'dart:math';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/backoff_policy.dart';

import 'fakes.dart';

void main() {
  group('BackoffPolicy', () {
    test('defaults to 2 to 30 s with ±20 % jitter', () {
      const policy = BackoffPolicy();

      expect(policy.minDelay, const Duration(seconds: 2));
      expect(policy.maxDelay, const Duration(seconds: 30));
      expect(policy.jitter, 0.2);
    });

    test('doubles from 2 s up to 30 s without jitter', () {
      const policy = BackoffPolicy(jitter: 0);
      final random = Random(1);

      expect(
        [for (var f = 1; f <= 7; f++) policy.delayFor(f, random).inSeconds],
        [2, 4, 8, 16, 30, 30, 30],
      );
    });

    test('stays at 30 s on very long outages without overflowing', () {
      const policy = BackoffPolicy(jitter: 0);

      for (final failures in [21, 22, 63, 64, 1000, 1 << 40]) {
        expect(
          policy.delayFor(failures, Random(1)),
          const Duration(seconds: 30),
          reason: '$failures failures',
        );
      }
    });

    test('throws a RangeError for fewer than one failure', () {
      const policy = BackoffPolicy();

      expect(() => policy.delayFor(0, Random(1)), throwsRangeError);
      expect(() => policy.delayFor(-3, Random(1)), throwsRangeError);
    });

    test('applies the lowest jitter when random gives 0', () {
      const policy = BackoffPolicy();
      final random = ConstantRandom(doubleValue: 0);

      // 8 s × 0.8 and 16 s × 0.8.
      expect(policy.delayFor(3, random), const Duration(milliseconds: 6400));
      expect(policy.delayFor(4, random), const Duration(milliseconds: 12800));
    });

    test('applies the highest jitter when random gives 1', () {
      const policy = BackoffPolicy();
      final random = ConstantRandom(doubleValue: 1);

      // 4 s × 1.2 and 16 s × 1.2.
      expect(policy.delayFor(2, random), const Duration(milliseconds: 4800));
      expect(policy.delayFor(4, random), const Duration(milliseconds: 19200));
    });

    test('never goes below 2 s or above 30 s with jitter', () {
      const policy = BackoffPolicy();

      expect(
        policy.delayFor(1, ConstantRandom(doubleValue: 0)),
        const Duration(seconds: 2),
      );
      expect(
        policy.delayFor(10, ConstantRandom(doubleValue: 1)),
        const Duration(seconds: 30),
      );
    });

    test('keeps the jitter within ±20 % and the 2–30 s range', () {
      const policy = BackoffPolicy();
      final random = Random(20261203);

      for (var failures = 1; failures <= 8; failures++) {
        final base = min(2000 * pow(2, failures - 1), 30000);
        final low = max(base * 0.8, 2000);
        final high = min(base * 1.2, 30000);
        for (var i = 0; i < 200; i++) {
          final ms = policy.delayFor(failures, random).inMilliseconds;
          expect(
            ms,
            inInclusiveRange(low.floor(), high.ceil()),
            reason: '$failures failures',
          );
        }
      }
    });

    test('spreads the delays of phones that failed together', () {
      const policy = BackoffPolicy();
      final random = Random(42);

      final delays = {for (var i = 0; i < 50; i++) policy.delayFor(3, random)};

      expect(delays.length, greaterThan(10));
    });

    test('is reproducible with the same seed', () {
      const policy = BackoffPolicy();
      List<Duration> run(int seed) {
        final random = Random(seed);
        return [for (var f = 1; f <= 6; f++) policy.delayFor(f, random)];
      }

      expect(run(7), run(7));
      expect(run(7), isNot(run(8)));
    });

    test('honours custom limits', () {
      const policy = BackoffPolicy(
        minDelay: Duration(milliseconds: 100),
        maxDelay: Duration(milliseconds: 500),
        jitter: 0,
      );

      expect(
        [
          for (var f = 1; f <= 5; f++)
            policy.delayFor(f, Random(1)).inMilliseconds,
        ],
        [100, 200, 400, 500, 500],
      );
    });
  });
}
