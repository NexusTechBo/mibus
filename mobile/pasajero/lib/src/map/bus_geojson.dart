import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'bus_map_view.dart';

String colorToHex(Color color) =>
    '#${(color.toARGB32() & 0xFFFFFF).toRadixString(16).padLeft(6, '0')}';

Color? colorFromHex(String? value) {
  if (value == null) return null;
  final hex = value.startsWith('#') ? value.substring(1) : value;
  if (hex.length != 6) return null;
  final parsed = int.tryParse(hex, radix: 16);
  return parsed == null ? null : Color(0xFF000000 | parsed);
}

Map<String, Object?> busesToGeoJson(List<MapBus> buses) => {
  'type': 'FeatureCollection',
  'features': [
    for (final bus in buses)
      {
        'type': 'Feature',
        'id': bus.id,
        'properties': {
          'id': bus.id,
          'label': bus.label ?? '',
          'stale': bus.stale,
          'color': colorToHex(bus.color ?? MiBusColors.bus),
          'textColor': colorToHex(
            bus.stale || bus.color != null ? Colors.white : MiBusColors.onBus,
          ),
        },
        'geometry': {
          'type': 'Point',
          'coordinates': [bus.position.lng, bus.position.lat],
        },
      },
  ],
};

Map<String, Object?> pointToGeoJson(GeoPoint? point) => {
  'type': 'FeatureCollection',
  'features': [
    if (point != null)
      {
        'type': 'Feature',
        'properties': <String, Object?>{},
        'geometry': {
          'type': 'Point',
          'coordinates': [point.lng, point.lat],
        },
      },
  ],
};

Map<String, Object?> routeToGeoJson(MapRoute? route) => {
  'type': 'FeatureCollection',
  'features': [
    if (route != null && route.points.length >= 2)
      {
        'type': 'Feature',
        'properties': {'color': colorToHex(route.color)},
        'geometry': {
          'type': 'LineString',
          'coordinates': [
            for (final point in route.points) [point.lng, point.lat],
          ],
        },
      },
  ],
};
