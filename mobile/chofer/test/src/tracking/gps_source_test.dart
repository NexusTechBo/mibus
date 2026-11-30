import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/gps_source.dart';

void main() {
  group('sanitizeSpeedKmh', () {
    test('converts m/s to km/h', () {
      expect(sanitizeSpeedKmh(0), 0);
      expect(sanitizeSpeedKmh(10), closeTo(36, 1e-9));
      expect(sanitizeSpeedKmh(6.5), closeTo(23.4, 1e-9));
    });

    test('gives null for a negative speed (unknown on some devices)', () {
      expect(sanitizeSpeedKmh(-1), isNull);
      expect(sanitizeSpeedKmh(-0.01), isNull);
    });

    test('gives null for NaN and infinities', () {
      expect(sanitizeSpeedKmh(double.nan), isNull);
      expect(sanitizeSpeedKmh(double.infinity), isNull);
      expect(sanitizeSpeedKmh(double.negativeInfinity), isNull);
    });

    test('accepts up to 200 km/h and gives null above', () {
      expect(sanitizeSpeedKmh(200 / 3.6), closeTo(200, 1e-9));
      expect(sanitizeSpeedKmh(56), isNull); // 201.6 km/h.
      expect(maxValidSpeedKmh, 200);
    });
  });

  group('sanitizeHeading', () {
    test('keeps a valid heading while moving', () {
      expect(sanitizeHeading(270, 23.4), 270);
      expect(sanitizeHeading(0, 10), 0);
      expect(sanitizeHeading(359.9, 10), 359.9);
    });

    test('gives null when the speed is unknown', () {
      expect(sanitizeHeading(270, null), isNull);
    });

    test('gives null below 1 km/h (Android reports 0 without bearing)', () {
      expect(minSpeedForHeadingKmh, 1);
      expect(sanitizeHeading(0, 0), isNull);
      expect(sanitizeHeading(90, 0.99), isNull);
      expect(sanitizeHeading(90, 1), 90);
    });

    test('gives null outside 0..<360', () {
      expect(sanitizeHeading(-0.1, 20), isNull);
      expect(sanitizeHeading(360, 20), isNull);
      expect(sanitizeHeading(720, 20), isNull);
    });

    test('gives null for NaN and infinities', () {
      expect(sanitizeHeading(double.nan, 20), isNull);
      expect(sanitizeHeading(double.infinity, 20), isNull);
    });
  });
}
