import 'direction.dart';
import 'json_fields.dart';

/// A bus position broadcast by the server to passengers and the panel.
///
/// Carries public data only.
final class BusMoved {
  /// Creates an event.
  const BusMoved({
    required this.busId,
    required this.lineId,
    required this.direction,
    required this.lat,
    required this.lng,
    required this.recordedAt,
    this.speedKmh,
    this.heading,
  });

  /// Parses the JSON contract of the event.
  ///
  /// Throws a [FormatException] if the payload does not match.
  factory BusMoved.fromJson(Map<String, Object?> json) => BusMoved(
    busId: readString(json, 'busId'),
    lineId: readString(json, 'lineId'),
    direction: Direction.fromJson(json['direction']),
    lat: readDouble(json, 'lat'),
    lng: readDouble(json, 'lng'),
    speedKmh: readOptionalDouble(json, 'speedKmh'),
    heading: readOptionalDouble(json, 'heading'),
    recordedAt: readUtcDateTime(json, 'recordedAt'),
  );

  /// The id of the bus.
  final String busId;

  /// The id of the line the bus is running.
  final String lineId;

  /// The direction the bus is running.
  final Direction direction;

  /// The latitude in degrees (WGS 84).
  final double lat;

  /// The longitude in degrees (WGS 84).
  final double lng;

  /// The speed in km/h, or `null` if unknown.
  final double? speedKmh;

  /// The heading in degrees clockwise from north, or `null` if unknown.
  final double? heading;

  /// The moment the driver's GPS recorded the position, in UTC.
  final DateTime recordedAt;

  /// The JSON contract of this event.
  Map<String, Object?> toJson() => {
    'busId': busId,
    'lineId': lineId,
    'direction': direction.toJson(),
    'lat': lat,
    'lng': lng,
    'speedKmh': speedKmh,
    'heading': heading,
    'recordedAt': writeUtcDateTime(recordedAt),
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
      other.recordedAt == recordedAt;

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
  );

  @override
  String toString() =>
      'BusMoved(busId: $busId, direction: ${direction.wireName}, '
      'recordedAt: ${writeUtcDateTime(recordedAt)})';
}
