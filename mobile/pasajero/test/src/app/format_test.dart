import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/app/format.dart';

void main() {
  group('formatDistance', () {
    test('shows exact meters below 100 m', () {
      expect(formatDistance(0), '0 m');
      expect(formatDistance(7), '7 m');
      expect(formatDistance(99), '99 m');
    });

    test('rounds to tens of meters from 100 m to 999 m', () {
      expect(formatDistance(120), '120 m');
      expect(formatDistance(124), '120 m');
      expect(formatDistance(125), '130 m');
      expect(formatDistance(994), '990 m');
    });

    test('uses kilometers with a decimal comma from 1 km', () {
      expect(formatDistance(1000), '1 km');
      expect(formatDistance(1200), '1,2 km');
      expect(formatDistance(1249), '1,2 km');
      expect(formatDistance(1250), '1,3 km');
      expect(formatDistance(2960), '3 km');
      expect(formatDistance(12340), '12,3 km');
    });

    test('shows 1 km for distances that round up to 1000 m', () {
      expect(formatDistance(995), '1 km');
      expect(formatDistance(999), '1 km');
    });
  });

  group('formatDistanceAway', () {
    test('prefixes the distance with "a"', () {
      expect(formatDistanceAway(120), 'a 120 m');
      expect(formatDistanceAway(1200), 'a 1,2 km');
    });
  });

  group('formatEta', () {
    test('shows "Llegando" up to 30 s', () {
      expect(formatEta(-5), 'Llegando');
      expect(formatEta(0), 'Llegando');
      expect(formatEta(30), 'Llegando');
    });

    test('rounds the minutes up after 30 s', () {
      expect(formatEta(31), '1 min');
      expect(formatEta(60), '1 min');
      expect(formatEta(61), '2 min');
      expect(formatEta(180), '3 min');
      expect(formatEta(181), '4 min');
    });

    test('etaMinutes never returns negative minutes', () {
      expect(etaMinutes(-10), 0);
      expect(etaMinutes(0), 0);
      expect(etaMinutes(1), 1);
    });
  });

  group('formatAgo', () {
    test('shows seconds below one minute and at least 1 s', () {
      expect(formatAgo(Duration.zero), 'hace 1 s');
      expect(formatAgo(const Duration(milliseconds: 400)), 'hace 1 s');
      expect(formatAgo(const Duration(seconds: 40)), 'hace 40 s');
      expect(formatAgo(const Duration(seconds: 59)), 'hace 59 s');
    });

    test('shows minutes, hours and days', () {
      expect(formatAgo(const Duration(seconds: 60)), 'hace 1 min');
      expect(formatAgo(const Duration(minutes: 5, seconds: 59)), 'hace 5 min');
      expect(formatAgo(const Duration(minutes: 59)), 'hace 59 min');
      expect(formatAgo(const Duration(hours: 2)), 'hace 2 h');
      expect(formatAgo(const Duration(hours: 23, minutes: 59)), 'hace 23 h');
      expect(formatAgo(const Duration(days: 1)), 'hace 1 día');
      expect(formatAgo(const Duration(days: 3)), 'hace 3 días');
    });
  });
}
