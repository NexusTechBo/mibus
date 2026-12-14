import 'package:mibus_core/mibus_core.dart';

String formatDistance(int meters) {
  final rounded = meters < 100 ? meters : (meters / 10).round() * 10;
  if (rounded < 1000) return '$rounded m';
  final tenths = (meters / 100).round();
  final whole = tenths ~/ 10;
  final decimal = tenths % 10;
  return decimal == 0 ? '$whole km' : '$whole,$decimal km';
}

String formatDistanceAway(int meters) => 'a ${formatDistance(meters)}';

const int arrivingSeconds = 30;

int etaMinutes(int seconds) => seconds <= 0 ? 0 : (seconds / 60).ceil();

String formatEta(int seconds) =>
    seconds <= arrivingSeconds ? 'Llegando' : '${etaMinutes(seconds)} min';

String formatAgo(Duration age) {
  final seconds = age.inSeconds;
  if (seconds < 60) return 'hace ${seconds < 1 ? 1 : seconds} s';
  final minutes = age.inMinutes;
  if (minutes < 60) return 'hace $minutes min';
  final hours = age.inHours;
  if (hours < 24) return 'hace $hours h';
  final days = age.inDays;
  return days == 1 ? 'hace 1 día' : 'hace $days días';
}

const List<String> _spanishMonths = [
  'enero',
  'febrero',
  'marzo',
  'abril',
  'mayo',
  'junio',
  'julio',
  'agosto',
  'septiembre',
  'octubre',
  'noviembre',
  'diciembre',
];

String formatLaPazDate(DateTime instant) {
  final local = toLaPazWallClock(instant);
  return '${local.day} de ${_spanishMonths[local.month - 1]} de ${local.year}';
}
