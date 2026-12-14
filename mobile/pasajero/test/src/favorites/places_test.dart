import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/favorites/favorites.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';

import '../fakes.dart';

const ({double lat, double lng}) _work = (lat: -17.3800, lng: -66.1600);

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('saves Casa with the current location and searches from it', (
    tester,
  ) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const ValueKey('place-home')));
    await tester.pumpAndSettle();
    expect(find.text('Guardar Casa'), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('place-use-location')));
    await tester.pumpAndSettle();

    expect(
      harness.container.read(favoritesProvider).place(PlaceKind.home),
      heroinas,
    );
    final origin = harness.container.read(searchOriginProvider);
    expect(origin?.source, OriginSource.picked);
    expect(origin?.label, 'Casa');
    expect(
      find.descendant(
        of: find.byKey(const ValueKey('nearby-sheet')),
        matching: find.text('Casa'),
      ),
      findsOneWidget,
    );
    expect(harness.store.values[favoritesKey], isNotNull);
    await harness.unmount(tester);
  });

  testWidgets('saves Trabajo from a point picked on the map', (tester) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    harness.mapView.last.onLongPress!(_work);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('place-work')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('place-use-picked')));
    await tester.pumpAndSettle();

    expect(
      harness.container.read(favoritesProvider).place(PlaceKind.work),
      _work,
    );
    expect(harness.container.read(searchOriginProvider)?.label, 'Trabajo');
    await harness.unmount(tester);
  });

  testWidgets(
    'uses a saved place with a tap and removes it with a long press',
    (tester) async {
      harness.store.values[favoritesKey] = {
        'places': {
          'home': {'lat': _work.lat, 'lng': _work.lng},
        },
      };
      await harness.pumpApp(tester);
      harness.location.emit(heroinas);
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const ValueKey('place-home')));
      await tester.pumpAndSettle();
      expect(harness.container.read(searchOriginProvider)?.point, _work);
      expect(harness.mapView.last.focus?.center, _work);

      await tester.longPress(find.byKey(const ValueKey('place-home')));
      await tester.pumpAndSettle();
      expect(find.text('Cambiar Casa'), findsOneWidget);
      await tester.tap(find.byKey(const ValueKey('place-remove')));
      await tester.pumpAndSettle();

      expect(
        harness.container.read(favoritesProvider).place(PlaceKind.home),
        isNull,
      );
      expect(
        harness.container.read(searchOriginProvider)?.source,
        OriginSource.location,
      );
      await harness.unmount(tester);
    },
  );

  test('keeps only valid favorites from storage', () {
    final favorites = Favorites.fromJson({
      'lines': [
        {
          'id': 'a',
          'code': '105',
          'name': 'Cala Cala',
          'color': '#0E6B55',
          'direction': 'Inbound',
        },
        {'id': 'b', 'code': '2', 'name': 'Sarco', 'direction': 'Norte'},
        {'id': 1},
        'x',
      ],
      'places': {
        'home': {'lat': -17.39, 'lng': -66.15},
        'gym': {'lat': 1, 'lng': 2},
        'work': {'lat': 'x'},
      },
    });

    expect(favorites.lines.map((line) => line.code), ['105', '2']);
    expect(favorites.lines.first.openDirection, Direction.inbound);
    expect(favorites.lines.last.direction, isNull);
    expect(favorites.lines.last.openDirection, Direction.outbound);
    expect(favorites.places.keys, [PlaceKind.home]);
    expect(Favorites.fromJson(favorites.toJson()).lines, favorites.lines);
    expect(Favorites.fromJson('nada').lines, isEmpty);
  });
}
