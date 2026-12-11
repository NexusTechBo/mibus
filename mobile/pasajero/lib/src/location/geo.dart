import 'dart:math';

typedef GeoPoint = ({double lat, double lng});

const GeoPoint plaza14DeSeptiembre = (lat: -17.3935, lng: -66.1570);

const double _earthRadiusM = 6371008.8;

double distanceMeters(GeoPoint a, GeoPoint b) {
  double radians(double degrees) => degrees * pi / 180;
  final dLat = radians(b.lat - a.lat);
  final dLng = radians(b.lng - a.lng);
  final h =
      pow(sin(dLat / 2), 2) +
      cos(radians(a.lat)) * cos(radians(b.lat)) * pow(sin(dLng / 2), 2);
  return 2 * _earthRadiusM * asin(min(1, sqrt(h)));
}

double roundCoordinate(double value, int decimals) {
  final factor = pow(10, decimals);
  return (value * factor).round() / factor;
}

GeoPoint roundPoint(GeoPoint point, int decimals) => (
  lat: roundCoordinate(point.lat, decimals),
  lng: roundCoordinate(point.lng, decimals),
);

GeoPoint? geoJsonPosition(List<num> position) => position.length < 2
    ? null
    : (lat: position[1].toDouble(), lng: position[0].toDouble());
