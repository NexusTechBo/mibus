import 'package:geolocator/geolocator.dart' as geo;

/// A raw reading of the GPS, before filtering.
final class GpsFix {
  /// Creates a reading.
  const GpsFix({
    required this.lat,
    required this.lng,
    required this.accuracyM,
    required this.timestamp,
    this.speedKmh,
    this.heading,
  });

  /// The latitude in degrees.
  final double lat;

  /// The longitude in degrees.
  final double lng;

  /// The horizontal accuracy in meters.
  final double accuracyM;

  /// The speed in km/h, or `null` if unknown.
  final double? speedKmh;

  /// The heading in degrees, or `null` if unknown.
  final double? heading;

  /// When the GPS took the reading, in UTC.
  final DateTime timestamp;
}

/// A stream of GPS readings, so the tracking logic can run against a fake.
abstract interface class GpsSource {
  /// Starts the GPS and emits a reading roughly every [interval].
  ///
  /// Cancelling the subscription stops the GPS.
  Stream<GpsFix> fixes({required Duration interval});
}

/// A [GpsSource] backed by `geolocator` (fused location provider).
///
/// Uses high accuracy and `distanceFilter: 0`, so it also reports while the
/// bus is stopped.
final class GeolocatorGpsSource implements GpsSource {
  /// Creates the source.
  const GeolocatorGpsSource();

  @override
  Stream<GpsFix> fixes({required Duration interval}) {
    final settings = geo.AndroidSettings(
      accuracy: geo.LocationAccuracy.high,
      distanceFilter: 0,
      intervalDuration: interval,
    );
    return geo.Geolocator.getPositionStream(locationSettings: settings)
        .map(_toFix);
  }

  static GpsFix _toFix(geo.Position position) {
    final speedKmh = sanitizeSpeedKmh(position.speed);
    return GpsFix(
      lat: position.latitude,
      lng: position.longitude,
      accuracyM: position.accuracy,
      speedKmh: speedKmh,
      heading: sanitizeHeading(position.heading, speedKmh),
      timestamp: position.timestamp.toUtc(),
    );
  }
}

/// The highest speed accepted from the GPS, in km/h.
const double maxValidSpeedKmh = 200;

/// Below this speed, in km/h, the GPS heading is noise and is not sent.
const double minSpeedForHeadingKmh = 1;

/// Converts a GPS speed in m/s to km/h, or `null` if it is not valid.
///
/// Negative values (unknown on some devices), NaN, infinities and speeds
/// above [maxValidSpeedKmh] give `null`.
double? sanitizeSpeedKmh(double speedMps) {
  if (!speedMps.isFinite || speedMps < 0) return null;
  final kmh = speedMps * 3.6;
  return kmh > maxValidSpeedKmh ? null : kmh;
}

/// Returns [heading] in degrees if it is valid, or `null`.
///
/// The heading is only meaningful while moving: it is dropped when
/// [speedKmh] is unknown or below [minSpeedForHeadingKmh] (Android reports
/// 0 when it has no bearing), and when it is NaN or outside 0..<360.
double? sanitizeHeading(double heading, double? speedKmh) {
  if (speedKmh == null || speedKmh < minSpeedForHeadingKmh) return null;
  if (!heading.isFinite || heading < 0 || heading >= 360) return null;
  return heading;
}
