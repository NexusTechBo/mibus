import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';

void main() {
  group('formatLaPazTime', () {
    test('shows the La Paz wall clock with seconds', () {
      expect(formatLaPazTime(DateTime.utc(2026, 12, 4, 14, 5, 9)), '10:05:09');
    });
  });

  group('formatLaPazHourMinute', () {
    test('converts UTC to La Paz (UTC-4)', () {
      expect(formatLaPazHourMinute(DateTime.utc(2026, 12, 4, 14, 5)), '10:05');
    });

    test('crosses midnight backwards', () {
      expect(formatLaPazHourMinute(DateTime.utc(2026, 12, 5, 2, 30)), '22:30');
    });

    test('accepts local DateTime values', () {
      final instant = DateTime.utc(2026, 12, 4, 23, 59);
      expect(formatLaPazHourMinute(instant.toLocal()), '19:59');
    });
  });

  group('formatDurationHm', () {
    for (final (duration, expected) in [
      (Duration.zero, '0 min'),
      (const Duration(minutes: 14, seconds: 59), '14 min'),
      (const Duration(hours: 1), '1 h'),
      (const Duration(hours: 2, minutes: 14), '2 h 14 min'),
      (const Duration(hours: 26, minutes: 5), '26 h 5 min'),
      (const Duration(minutes: -5), '0 min'),
    ]) {
      test('$duration → $expected', () {
        expect(formatDurationHm(duration), expected);
      });
    }
  });

  group('formatLaPazDayName', () {
    test('names the day in Spanish with the day of month', () {
      expect(formatLaPazDayName(DateTime.utc(2026, 11, 27, 15)), 'Viernes 27');
    });

    test('uses the La Paz date, not the UTC date', () {
      expect(formatLaPazDayName(DateTime.utc(2026, 11, 28, 2)), 'Viernes 27');
    });

    test('covers every weekday with accents', () {
      final names = [
        for (var day = 23; day <= 29; day++)
          laPazWeekdayName(DateTime.utc(2026, 11, day, 12)),
      ];
      expect(names, [
        'Lunes',
        'Martes',
        'Miércoles',
        'Jueves',
        'Viernes',
        'Sábado',
        'Domingo',
      ]);
    });
  });
}
