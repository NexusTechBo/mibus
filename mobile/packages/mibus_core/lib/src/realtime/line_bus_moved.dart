import 'direction.dart';
import 'json_fields.dart';
import 'occupancy.dart';

final class LineBusMoved {
  const LineBusMoved({
    required this.busId,
    required this.lat,
    required this.lng,
    required this.recordedAt,
    this.speedKmh,
    this.heading,
    this.internalNumber,
    this.progressM,
    this.avgSpeedKmh,
    this.occupancy,
    this.routeId,
  });

  factory LineBusMoved.fromJson(Map<String, Object?> json) => LineBusMoved(
    busId: readString(json, 'busId'),
    lat: readDouble(json, 'lat'),
    lng: readDouble(json, 'lng'),
    speedKmh: readOptionalDouble(json, 'speedKmh'),
    heading: readOptionalDouble(json, 'heading'),
    recordedAt: readUtcDateTime(json, 'recordedAt'),
    internalNumber: readOptionalString(json, 'internalNumber'),
    progressM: readOptionalInt(json, 'progressM'),
    avgSpeedKmh: readOptionalDouble(json, 'avgSpeedKmh'),
    occupancy: Occupancy.tryFromJson(json['occupancy']),
    routeId: readOptionalString(json, 'routeId'),
  );

  final String busId;

  final double lat;

  final double lng;

  final double? speedKmh;

  final double? heading;

  final DateTime recordedAt;

  final String? internalNumber;

  final int? progressM;

  final double? avgSpeedKmh;

  final Occupancy? occupancy;

  final String? routeId;

  Map<String, Object?> toJson() => {
    'busId': busId,
    'lat': lat,
    'lng': lng,
    'speedKmh': ?speedKmh,
    'heading': ?heading,
    'recordedAt': writeUtcDateTime(recordedAt),
    'internalNumber': ?internalNumber,
    'progressM': ?progressM,
    'avgSpeedKmh': ?avgSpeedKmh,
    'occupancy': ?occupancy?.toJson(),
    'routeId': ?routeId,
  };

  @override
  bool operator ==(Object other) =>
      other is LineBusMoved &&
      other.busId == busId &&
      other.lat == lat &&
      other.lng == lng &&
      other.speedKmh == speedKmh &&
      other.heading == heading &&
      other.recordedAt == recordedAt &&
      other.internalNumber == internalNumber &&
      other.progressM == progressM &&
      other.avgSpeedKmh == avgSpeedKmh &&
      other.occupancy == occupancy &&
      other.routeId == routeId;

  @override
  int get hashCode => Object.hash(
    busId,
    lat,
    lng,
    speedKmh,
    heading,
    recordedAt,
    internalNumber,
    progressM,
    avgSpeedKmh,
    occupancy,
    routeId,
  );

  @override
  String toString() =>
      'LineBusMoved(busId: $busId, recordedAt: ${writeUtcDateTime(recordedAt)})';
}

final class LineBusMovedEvent {
  const LineBusMovedEvent({
    required this.lineId,
    required this.direction,
    required this.bus,
  });

  final String lineId;

  final Direction direction;

  final LineBusMoved bus;

  @override
  bool operator ==(Object other) =>
      other is LineBusMovedEvent &&
      other.lineId == lineId &&
      other.direction == direction &&
      other.bus == bus;

  @override
  int get hashCode => Object.hash(lineId, direction, bus);

  @override
  String toString() =>
      'LineBusMovedEvent(lineId: $lineId, direction: ${direction.wireName}, '
      'bus: $bus)';
}
