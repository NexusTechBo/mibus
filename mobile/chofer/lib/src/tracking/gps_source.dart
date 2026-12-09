import 'package:geolocator/geolocator.dart' as geo;

final class GpsFix {
  const GpsFix({
    required this.lat,
    required this.lng,
    required this.accuracyM,
    required this.timestamp,
    this.speedKmh,
    this.heading,
  });

  final double lat;

  final double lng;

  final double accuracyM;

  final double? speedKmh;

  final double? heading;

  final DateTime timestamp;
}

abstract interface class GpsSource {
  Stream<GpsFix> fixes({required Duration interval});

  Future<bool> isServiceEnabled();
}

final class GpsServiceDisabledException implements Exception {
  const GpsServiceDisabledException();

  @override
  String toString() => 'El GPS del celular está apagado';
}

final class GeolocatorGpsSource implements GpsSource {
  const GeolocatorGpsSource();

  @override
  Stream<GpsFix> fixes({required Duration interval}) {
    final settings = geo.AndroidSettings(
      accuracy: geo.LocationAccuracy.high,
      distanceFilter: 0,
      intervalDuration: interval,
    );
    return geo.Geolocator.getPositionStream(locationSettings: settings)
        .map(_toFix)
        .handleError(
          (Object _) => throw const GpsServiceDisabledException(),
          test: (error) => error is geo.LocationServiceDisabledException,
        );
  }

  @override
  Future<bool> isServiceEnabled() => geo.Geolocator.isLocationServiceEnabled();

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

const double maxValidSpeedKmh = 200;

const double minSpeedForHeadingKmh = 1;

double? sanitizeSpeedKmh(double speedMps) {
  if (!speedMps.isFinite || speedMps < 0) return null;
  final kmh = speedMps * 3.6;
  return kmh > maxValidSpeedKmh ? null : kmh;
}

double? sanitizeHeading(double heading, double? speedKmh) {
  if (speedKmh == null || speedKmh < minSpeedForHeadingKmh) return null;
  if (!heading.isFinite || heading < 0 || heading >= 360) return null;
  return heading;
}
