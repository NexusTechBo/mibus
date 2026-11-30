import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';

/// Largest and smallest values of a 64-bit `int` on the Dart VM.
///
/// Written as literals instead of `1 << 63` so the intent is explicit.
const _maxInt = 9223372036854775807;
const _minInt = -9223372036854775808;

void main() {
  group('formatBs', () {
    group('amounts below one boliviano', () {
      test('formats zero as Bs 0,00', () {
        expect(formatBs(0), 'Bs 0,00');
      });

      test('pads a single-digit amount of cents', () {
        expect(formatBs(5), 'Bs 0,05');
      });

      test('formats two-digit amounts of cents', () {
        expect(formatBs(50), 'Bs 0,50');
        expect(formatBs(99), 'Bs 0,99');
      });
    });

    group('amounts without thousands separator', () {
      test('formats a typical fare (300 cents)', () {
        expect(formatBs(300), 'Bs 3,00');
      });

      test('formats one boliviano exactly', () {
        expect(formatBs(100), 'Bs 1,00');
      });

      test('keeps both decimals when they are not zero', () {
        expect(formatBs(250), 'Bs 2,50');
        expect(formatBs(1), 'Bs 0,01');
      });

      test('formats the largest amount before the first dot', () {
        expect(formatBs(99999), 'Bs 999,99');
      });
    });

    group('thousands separator', () {
      test('adds a dot at exactly one thousand', () {
        expect(formatBs(100000), 'Bs 1.000,00');
      });

      test('formats amounts with thousands and cents', () {
        expect(formatBs(123456), 'Bs 1.234,56');
      });

      test('groups by three digits at each order of magnitude', () {
        expect(formatBs(1000000), 'Bs 10.000,00');
        expect(formatBs(10000000), 'Bs 100.000,00');
        expect(formatBs(100000000), 'Bs 1.000.000,00');
      });

      test('formats millions with several dots', () {
        expect(formatBs(123456789), 'Bs 1.234.567,89');
        expect(formatBs(99999999999), 'Bs 999.999.999,99');
      });
    });

    group('negative amounts', () {
      test('puts the minus sign before the currency symbol', () {
        expect(formatBs(-300), '-Bs 3,00');
      });

      test('formats negative amounts below one boliviano', () {
        expect(formatBs(-5), '-Bs 0,05');
        expect(formatBs(-50), '-Bs 0,50');
      });

      test('groups thousands in negative amounts', () {
        expect(formatBs(-123456), '-Bs 1.234,56');
        expect(formatBs(-123456789), '-Bs 1.234.567,89');
      });
    });

    group('int extremes', () {
      test('formats the maximum int without throwing', () {
        expect(formatBs(_maxInt), 'Bs 92.233.720.368.547.758,07');
      });

      test('formats the minimum int without throwing', () {
        // `_minInt.abs()` overflows on the VM; the implementation must not
        // rely on it.
        expect(formatBs(_minInt), '-Bs 92.233.720.368.547.758,08');
      });
    });
  });
}
