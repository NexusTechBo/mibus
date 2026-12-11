import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../location/geo.dart';
import 'map_config.dart';
import 'maplibre_bus_map_view.dart';

export '../location/geo.dart' show GeoPoint;

final class MapBus {
  const MapBus({
    required this.id,
    required this.position,
    this.label,
    this.color,
    this.stale = false,
  });

  final String id;

  final GeoPoint position;

  final String? label;

  final Color? color;

  final bool stale;

  @override
  bool operator ==(Object other) =>
      other is MapBus &&
      other.id == id &&
      other.position == position &&
      other.label == label &&
      other.color == color &&
      other.stale == stale;

  @override
  int get hashCode => Object.hash(id, position, label, color, stale);
}

final class MapRoute {
  const MapRoute({required this.points, required this.color, this.id});

  final List<GeoPoint> points;

  final Color color;

  final String? id;

  @override
  bool operator ==(Object other) =>
      other is MapRoute &&
      other.id == id &&
      other.color == color &&
      (id != null || listEquals(other.points, points));

  @override
  int get hashCode => Object.hash(id, color, id == null ? points.length : 0);
}

final class MapFocus {
  const MapFocus.point(this.center, {this.zoom = 15, required this.revision})
    : southwest = null,
      northeast = null;

  const MapFocus.bounds({
    required GeoPoint this.southwest,
    required GeoPoint this.northeast,
    required this.revision,
  }) : center = null,
       zoom = null;

  final GeoPoint? center;

  final double? zoom;

  final GeoPoint? southwest;

  final GeoPoint? northeast;

  final int revision;

  static MapFocus? fitting(List<GeoPoint> points, {required int revision}) {
    if (points.isEmpty) return null;
    var south = points.first.lat;
    var north = south;
    var west = points.first.lng;
    var east = west;
    for (final point in points) {
      if (point.lat < south) south = point.lat;
      if (point.lat > north) north = point.lat;
      if (point.lng < west) west = point.lng;
      if (point.lng > east) east = point.lng;
    }
    return MapFocus.bounds(
      southwest: (lat: south, lng: west),
      northeast: (lat: north, lng: east),
      revision: revision,
    );
  }
}

abstract interface class BusMapView {
  Widget build({
    Key? key,
    required BusMapConfig config,
    required List<MapBus> buses,
    GeoPoint? userLocation,
    MapRoute? route,
    MapFocus? focus,
    ValueChanged<GeoPoint>? onLongPress,
    ValueChanged<GeoPoint>? onCameraIdle,
  });
}

final busMapViewProvider = Provider<BusMapView>(
  (ref) => const MapLibreBusMapView(),
);
