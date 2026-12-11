import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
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
              'properties': {
                'id': 'b1',
                'label': '12',
                'stale': false,
                'color': '#f2b01e',
                'textColor': '#3a2a00',
              },
              'geometry': {
                'type': 'Point',
                'coordinates': [-66.15, -17.39],
              },
            },
            {
              'type': 'Feature',
              'id': 'b2',
              'properties': {
                'id': 'b2',
                'label': '',
                'stale': true,
                'color': '#f2b01e',
                'textColor': '#ffffff',
              },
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

  group('colors and other layers', () {
    test('parses and writes line colors', () {
      expect(colorFromHex('#0E6B55'), const Color(0xFF0E6B55));
      expect(colorFromHex('7A5AF8'), const Color(0xFF7A5AF8));
      expect(colorFromHex('#12'), isNull);
      expect(colorFromHex(null), isNull);
      expect(colorToHex(const Color(0xFF0E6B55)), '#0e6b55');
    });

    test('uses the line color with white text when given', () {
      final geojson = busesToGeoJson(const [
        MapBus(
          id: 'l1',
          position: (lat: -17.39, lng: -66.15),
          label: '105',
          color: Color(0xFF7A5AF8),
        ),
      ]);
      final features = geojson['features']! as List<Object?>;
      final properties =
          (features.single! as Map<String, Object?>)['properties']!
              as Map<String, Object?>;
      expect(properties['color'], '#7a5af8');
      expect(properties['textColor'], '#ffffff');
    });

    test('writes the route as a LineString and the user as a Point', () {
      final route = routeToGeoJson(
        const MapRoute(
          points: [(lat: -17.39, lng: -66.15), (lat: -17.40, lng: -66.16)],
          color: Color(0xFF0E6B55),
        ),
      );
      final line =
          (route['features']! as List<Object?>).single! as Map<String, Object?>;
      expect(line['geometry'], {
        'type': 'LineString',
        'coordinates': [
          [-66.15, -17.39],
          [-66.16, -17.40],
        ],
      });
      expect(routeToGeoJson(null)['features'], isEmpty);
      expect(pointToGeoJson(null)['features'], isEmpty);
      expect(
        ((pointToGeoJson((lat: -17.39, lng: -66.15))['features']!
                    as List<Object?>)
                .single!
            as Map<String, Object?>)['geometry'],
        {
          'type': 'Point',
          'coordinates': [-66.15, -17.39],
        },
      );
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
