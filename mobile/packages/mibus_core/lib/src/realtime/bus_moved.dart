import 'direction.dart';
import 'json_fields.dart';
import 'occupancy.dart';

final class BusMoved {
  const BusMoved({
    required this.busId,
    required this.lineId,
    required this.direction,
    required this.lat,
    required this.lng,
    required this.recordedAt,
    this.speedKmh,
    this.heading,
    this.internalNumber,
    this.plate,
    this.progressM,
    this.routeLengthM,
    this.avgSpeedKmh,
    this.occupancy,
  });

  factory BusMoved.fromJson(Map<String, Object?> json) => BusMoved(
    busId: readString(json, 'busId'),
    lineId: readString(json, 'lineId'),
    direction: Direction.fromJson(json['direction']),
    lat: readDouble(json, 'lat'),
    lng: readDouble(json, 'lng'),
    speedKmh: readOptionalDouble(json, 'speedKmh'),
    heading: readOptionalDouble(json, 'heading'),
    recordedAt: readUtcDateTime(json, 'recordedAt'),
    internalNumber: readOptionalString(json, 'internalNumber'),
    plate: readOptionalString(json, 'plate'),
    progressM: readOptionalInt(json, 'progressM'),
    routeLengthM: readOptionalInt(json, 'routeLengthM'),
    avgSpeedKmh: readOptionalDouble(json, 'avgSpeedKmh'),
    occupancy: Occupancy.tryFromJson(json['occupancy']),
  );

  final String busId;

  final String lineId;

  final Direction direction;

  final double lat;

  final double lng;

  final double? speedKmh;

  final double? heading;

  final DateTime recordedAt;

  final String? internalNumber;

  final String? plate;

  final int? progressM;

  final int? routeLengthM;

  final double? avgSpeedKmh;

  final Occupancy? occupancy;

  Map<String, Object?> toJson() => {
    'busId': busId,
    'lineId': lineId,
    'direction': direction.toJson(),
    'lat': lat,
    'lng': lng,
    'speedKmh': speedKmh,
    'heading': heading,
    'recordedAt': writeUtcDateTime(recordedAt),
    'internalNumber': internalNumber,
    'plate': plate,
    'progressM': progressM,
    'routeLengthM': routeLengthM,
    'avgSpeedKmh': avgSpeedKmh,
    'occupancy': occupancy?.toJson(),
  };

  @override
  bool operator ==(Object other) =>
      other is BusMoved &&
      other.busId == busId &&
      other.lineId == lineId &&
      other.direction == direction &&
      other.lat == lat &&
      other.lng == lng &&
      other.speedKmh == speedKmh &&
      other.heading == heading &&
      other.recordedAt == recordedAt &&
      other.internalNumber == internalNumber &&
      other.plate == plate &&
      other.progressM == progressM &&
      other.routeLengthM == routeLengthM &&
      other.avgSpeedKmh == avgSpeedKmh &&
      other.occupancy == occupancy;

  @override
  int get hashCode => Object.hash(
    busId,
    lineId,
    direction,
    lat,
    lng,
    speedKmh,
    heading,
    recordedAt,
    internalNumber,
    plate,
    progressM,
    routeLengthM,
    avgSpeedKmh,
    occupancy,
  );

  @override
  String toString() =>
      'BusMoved(busId: $busId, direction: ${direction.wireName}, '
      'recordedAt: ${writeUtcDateTime(recordedAt)})';
}
