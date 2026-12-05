const Duration laPazUtcOffset = Duration(hours: -4);

DateTime toLaPazWallClock(DateTime instant) =>
    instant.toUtc().add(laPazUtcOffset);

String formatLaPazTime(DateTime instant) {
  final local = toLaPazWallClock(instant);
  String two(int value) => value.toString().padLeft(2, '0');
  return '${two(local.hour)}:${two(local.minute)}:${two(local.second)}';
}

String formatLaPazHourMinute(DateTime instant) {
  final local = toLaPazWallClock(instant);
  String two(int value) => value.toString().padLeft(2, '0');
  return '${two(local.hour)}:${two(local.minute)}';
}

String formatDurationHm(Duration duration) {
  final totalMinutes = duration.isNegative ? 0 : duration.inMinutes;
  final hours = totalMinutes ~/ 60;
  final minutes = totalMinutes % 60;
  if (hours == 0) return '$minutes min';
  if (minutes == 0) return '$hours h';
  return '$hours h $minutes min';
}

const List<String> _spanishWeekdays = [
  'Lunes',
  'Martes',
  'Miércoles',
  'Jueves',
  'Viernes',
  'Sábado',
  'Domingo',
];

String laPazWeekdayName(DateTime instant) =>
    _spanishWeekdays[toLaPazWallClock(instant).weekday - 1];

String formatLaPazDayName(DateTime instant) =>
    '${laPazWeekdayName(instant)} ${toLaPazWallClock(instant).day}';
