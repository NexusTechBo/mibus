const Duration laPazUtcOffset = Duration(hours: -4);

DateTime toLaPazWallClock(DateTime instant) =>
    instant.toUtc().add(laPazUtcOffset);

String formatLaPazTime(DateTime instant) {
  final local = toLaPazWallClock(instant);
  String two(int value) => value.toString().padLeft(2, '0');
  return '${two(local.hour)}:${two(local.minute)}:${two(local.second)}';
}
