import 'json_fields.dart';

final class Position {
  const Position({
    required this.seq,
    required this.lat,
    required this.lng,
    required this.accuracyM,
    required this.recordedAt,
    this.speedKmh,
    this.heading,
  });

  factory Position.fromJson(Map<String, Object?> json) => Position(
    seq: readInt(json, 'seq'),
    lat: readDouble(json, 'lat'),
    lng: readDouble(json, 'lng'),
    accuracyM: readDouble(json, 'accuracyM'),
    speedKmh: readOptionalDouble(json, 'speedKmh'),
    heading: readOptionalDouble(json, 'heading'),
    recordedAt: readUtcDateTime(json, 'recordedAt'),
  );

  final int seq;

  final double lat;

  final double lng;

  final double accuracyM;

  final double? speedKmh;

  final double? heading;

  final DateTime recordedAt;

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
