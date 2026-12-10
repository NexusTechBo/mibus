import 'bus_map_view.dart';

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
        },
        'geometry': {
          'type': 'Point',
          'coordinates': [bus.position.lng, bus.position.lat],
        },
      },
  ],
};
