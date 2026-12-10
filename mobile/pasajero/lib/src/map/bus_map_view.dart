import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'map_config.dart';
import 'maplibre_bus_map_view.dart';

typedef GeoPoint = ({double lat, double lng});

final class MapBus {
  const MapBus({
    required this.id,
    required this.position,
    this.label,
    this.stale = false,
  });

  final String id;

  final GeoPoint position;

  final String? label;

  final bool stale;

  @override
  bool operator ==(Object other) =>
      other is MapBus &&
      other.id == id &&
      other.position == position &&
      other.label == label &&
      other.stale == stale;

  @override
  int get hashCode => Object.hash(id, position, label, stale);
}

abstract interface class BusMapView {
  Widget build({
    Key? key,
    required BusMapConfig config,
    required List<MapBus> buses,
  });
}

final busMapViewProvider = Provider<BusMapView>(
  (ref) => const MapLibreBusMapView(),
);
