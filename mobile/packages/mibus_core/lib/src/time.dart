/// Offset of `America/La_Paz` from UTC.
///
/// Bolivia has used UTC-4 all year round, without daylight saving time,
/// since 1932, so a fixed offset is exact and avoids shipping a time zone
/// database just to display times.
const Duration laPazUtcOffset = Duration(hours: -4);

/// Converts [instant] to the wall-clock time of `America/La_Paz`.
///
/// The returned value is a UTC [DateTime] whose fields hold the La Paz
/// wall-clock time; use it only for display.
DateTime toLaPazWallClock(DateTime instant) =>
    instant.toUtc().add(laPazUtcOffset);

/// Formats [instant] as `HH:mm:ss` in `America/La_Paz`.
String formatLaPazTime(DateTime instant) {
  final local = toLaPazWallClock(instant);
  String two(int value) => value.toString().padLeft(2, '0');
  return '${two(local.hour)}:${two(local.minute)}:${two(local.second)}';
}
