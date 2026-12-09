import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

String directionName(Direction direction) => switch (direction) {
  Direction.outbound => 'Ida',
  Direction.inbound => 'Vuelta',
};

Direction otherDirection(Direction direction) => switch (direction) {
  Direction.outbound => Direction.inbound,
  Direction.inbound => Direction.outbound,
};

RouteEndResponse? routeEndFor(
  List<RouteEndResponse> routeEnds,
  Direction direction,
) {
  for (final end in routeEnds) {
    if (end.direction == direction) return end;
  }
  return null;
}

String? destinationOf(List<RouteEndResponse> routeEnds, Direction direction) =>
    _nonEmpty(routeEndFor(routeEnds, direction)?.toName);

String? originOf(List<RouteEndResponse> routeEnds, Direction direction) =>
    _nonEmpty(routeEndFor(routeEnds, direction)?.fromName);

String? _nonEmpty(String? value) =>
    value == null || value.trim().isEmpty ? null : value.trim();

Occupancy occupancyOf(OccupancyLevel level) => switch (level) {
  OccupancyLevel.empty => Occupancy.empty,
  OccupancyLevel.seats => Occupancy.seats,
  OccupancyLevel.full => Occupancy.full,
};

OccupancyLevel levelOf(Occupancy occupancy) => switch (occupancy) {
  Occupancy.empty => OccupancyLevel.empty,
  Occupancy.seats => OccupancyLevel.seats,
  Occupancy.full => OccupancyLevel.full,
};

String neighborText(BusNeighbor? neighbor) {
  if (neighbor == null) return 'Sin bus cerca';
  final minutes = neighbor.gapMinutes < 1 ? 1 : neighbor.gapMinutes;
  return 'Int. ${neighbor.internalNumber} · $minutes min';
}

int? progressPercent(BusProgress? progress, String? currentTripId) {
  if (progress == null || currentTripId == null) return null;
  if (progress.tripId != currentTripId || progress.routeLengthM <= 0) {
    return null;
  }
  final percent = (progress.progressM * 100 / progress.routeLengthM).round();
  return percent.clamp(0, 100);
}

String formatIsoDate(String isoDate) {
  final parts = isoDate.split('-');
  if (parts case [final year, final month, final day]) {
    return '$day/$month/$year';
  }
  return isoDate;
}

String tripsText(int trips) => trips == 1 ? '1 vuelta' : '$trips vueltas';

String shiftsText(int shifts) => shifts == 1 ? '1 turno' : '$shifts turnos';

String formatHoursMinutes(int totalMinutes) {
  final minutes = totalMinutes < 0 ? 0 : totalMinutes;
  final hours = minutes ~/ 60;
  final rest = minutes % 60;
  if (hours == 0) return '$rest min';
  if (rest == 0) return '$hours h';
  return '$hours h ${rest.toString().padLeft(2, '0')}';
}

String formatKm(num? km) {
  if (km == null) return '—';
  final rounded = km.round();
  return '$rounded km';
}
