import 'json_fields.dart';

/// A GPS position recorded by the driver app.
///
/// [seq] grows by one for each position within a driver session; the
/// server uses `(sessionId, seq)` to discard duplicates.
final class Position {
  /// Creates a position.
  const Position({
    required this.seq,
    required this.lat,
    required this.lng,
    required this.accuracyM,
    required this.recordedAt,
    this.speedKmh,
    this.heading,
  });

  /// Parses the JSON contract of a position.
  ///
  /// Throws a [FormatException] if a required field is missing or has the
  /// wrong type.
  factory Position.fromJson(Map<String, Object?> json) => Position(
    seq: readInt(json, 'seq'),
    lat: readDouble(json, 'lat'),
    lng: readDouble(json, 'lng'),
    accuracyM: readDouble(json, 'accuracyM'),
    speedKmh: readOptionalDouble(json, 'speedKmh'),
    heading: readOptionalDouble(json, 'heading'),
    recordedAt: readUtcDateTime(json, 'recordedAt'),
  );

  /// The sequence number within the driver session.
  final int seq;

  /// The latitude in degrees (WGS 84).
  final double lat;

  /// The longitude in degrees (WGS 84).
  final double lng;

  /// The horizontal accuracy reported by the GPS, in meters.
  final double accuracyM;

  /// The speed in km/h, or `null` if the GPS did not report it.
  final double? speedKmh;

  /// The heading in degrees clockwise from north, or `null` if unknown.
  final double? heading;

  /// The moment the GPS recorded the position, in UTC.
  final DateTime recordedAt;

  /// The JSON contract of this position.
  Map<String, Object?> toJson() => {
    'seq': seq,
    'lat': lat,
    'lng': lng,
    'accuracyM': accuracyM,
    'speedKmh': speedKmh,
    'heading': heading,
    'recordedAt': writeUtcDateTime(recordedAt),
  };

  @override
  bool operator ==(Object other) =>
      other is Position &&
      other.seq == seq &&
      other.lat == lat &&
      other.lng == lng &&
      other.accuracyM == accuracyM &&
      other.speedKmh == speedKmh &&
      other.heading == heading &&
      other.recordedAt == recordedAt;

  @override
  int get hashCode =>
      Object.hash(seq, lat, lng, accuracyM, speedKmh, heading, recordedAt);

  @override
  String toString() => 'Position(seq: $seq, lat: $lat, lng: $lng)';
}
