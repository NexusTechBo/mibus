import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/map/bus_geojson.dart';
import 'package:mibus_pasajero/src/map/bus_map_view.dart';
import 'package:mibus_pasajero/src/map/map_config.dart';

void main() {
  group('busesToGeoJson', () {
    test(
      'writes a FeatureCollection with lng, lat points and top-level ids',
      () {
        final geojson = busesToGeoJson(const [
          MapBus(id: 'b1', position: (lat: -17.39, lng: -66.15), label: '12'),
          MapBus(id: 'b2', position: (lat: -17.40, lng: -66.16), stale: true),
        ]);

        expect(geojson, {
          'type': 'FeatureCollection',
          'features': [
            {
              'type': 'Feature',
              'id': 'b1',
              'properties': {'id': 'b1', 'label': '12', 'stale': false},
              'geometry': {
                'type': 'Point',
                'coordinates': [-66.15, -17.39],
              },
            },
            {
              'type': 'Feature',
              'id': 'b2',
              'properties': {'id': 'b2', 'label': '', 'stale': true},
              'geometry': {
                'type': 'Point',
                'coordinates': [-66.16, -17.40],
              },
            },
          ],
        });
      },
    );

    test('writes an empty collection without buses', () {
      expect(busesToGeoJson(const []), {
        'type': 'FeatureCollection',
        'features': <Object?>[],
      });
    });
  });

  group('map config', () {
    test('defaults to the OpenFreeMap positron style', () {
      expect(mapStyleUrl, openFreeMapPositronStyleUrl);
    });

    test('credits OpenFreeMap and OpenStreetMap for the default style', () {
      final text = mapAttributionFor(openFreeMapPositronStyleUrl);

      expect(text, contains('OpenFreeMap'));
      expect(text, contains('© OpenStreetMap'));
    });

    test('always credits OpenStreetMap with another style', () {
      expect(
        mapAttributionFor('https://tiles.mibus.bo/style.json'),
        '© OpenStreetMap',
      );
    });

    test('centers on Plaza 14 de Septiembre', () {
      expect(cochabambaCenter.lat, closeTo(-17.3935, 0.0001));
      expect(cochabambaCenter.lng, closeTo(-66.1570, 0.0001));
    });
  });
}
