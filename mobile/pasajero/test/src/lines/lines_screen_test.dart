import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/favorites/favorites.dart';
import 'package:mibus_pasajero/src/lines/line_detail_screen.dart';
import 'package:mibus_pasajero/src/location/location_gateway.dart';

import '../fakes.dart';

Future<void> _openLines(WidgetTester tester, AppHarness harness) async {
  await harness.pumpApp(tester);
  harness.location.emit(heroinas);
  await tester.pumpAndSettle();
  harness.container.read(routerProvider).go(AppRoutes.lines);
  await tester.pumpAndSettle();
}

Direction _openedDirection(WidgetTester tester) => tester
    .widget<LineDetailScreen>(find.byType(LineDetailScreen))
    .initialDirection;

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('lists the nearby lines and explains how to add favorites', (
    tester,
  ) async {
    await _openLines(tester, harness);

    expect(find.byKey(const ValueKey('no-favorites')), findsOneWidget);
    expect(find.byKey(const ValueKey('nearby-line-$line105')), findsOneWidget);
    expect(find.text('a 120 m · hacia La Cancha'), findsOneWidget);
    expect(find.text('Tu ubicación'), findsOneWidget);
    expect(harness.repository.count('arrivals:'), 1);
    await harness.unmount(tester);
  });

  testWidgets('marks a favorite from the detail and shows it everywhere', (
    tester,
  ) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();
    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineDetail(line105, Direction.outbound));
    await tester.pumpAndSettle();

    await tester.tap(find.byTooltip('Agregar la línea 105 a favoritas'));
    await tester.pumpAndSettle();
    expect(find.byTooltip('Quitar la línea 105 de favoritas'), findsOneWidget);
    final stored = harness.store.values[favoritesKey]! as Map<String, Object?>;
    expect((stored['lines']! as List<Object?>).length, 1);

    await tester.tap(find.byTooltip('Volver'));
    await tester.pumpAndSettle();
    expect(
      find.byKey(const ValueKey('favorite-chip-$line105')),
      findsOneWidget,
    );

    harness.container.read(routerProvider).go(AppRoutes.lines);
    await tester.pumpAndSettle();
    expect(
      find.byKey(const ValueKey('favorite-line-$line105')),
      findsOneWidget,
    );

    await tester.tap(find.byKey(const ValueKey('favorite-line-$line105')));
    await tester.pumpAndSettle();
    expect(find.byType(LineDetailScreen), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('opens favorites in their first published direction', (
    tester,
  ) async {
    harness.store.values[favoritesKey] = {
      'lines': [
        {
          'id': line105,
          'code': '105',
          'name': 'Cala Cala – La Cancha',
          'color': '#0E6B55',
          'direction': 'Inbound',
        },
      ],
    };
    harness.repository.detail = lineDetailFixture(inboundFirst: true);
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const ValueKey('favorite-chip-$line105')));
    await tester.pumpAndSettle();
    expect(find.byType(LineDetailScreen), findsOneWidget);
    expect(_openedDirection(tester), Direction.inbound);

    harness.container.read(routerProvider).go(AppRoutes.lines);
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('favorite-line-$line105')));
    await tester.pumpAndSettle();
    expect(_openedDirection(tester), Direction.inbound);
    await harness.unmount(tester);
  });

  testWidgets('refreshes a favorite with the data of the opened line', (
    tester,
  ) async {
    harness.store.values[favoritesKey] = {
      'lines': [
        {'id': line105, 'code': '10', 'name': 'Nombre viejo', 'color': ''},
      ],
    };
    await harness.pumpApp(tester);
    await tester.pumpAndSettle();
    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineDetail(line105, Direction.outbound));
    await tester.pumpAndSettle();

    final favorite = harness.container.read(favoritesProvider).lines.single;
    expect(favorite.code, '105');
    expect(favorite.name, 'Cala Cala – La Cancha');
    expect(favorite.color, isNotEmpty);
    expect(favorite.direction, Direction.outbound);
    final stored = harness.store.values[favoritesKey]! as Map<String, Object?>;
    expect(
      (stored['lines']! as List<Object?>).single,
      containsPair('code', '105'),
    );
    await harness.unmount(tester);
  });

  testWidgets('searches lines and opens a result', (tester) async {
    harness.repository.searchResults = [
      api.PublicLineSummaryResponse.fromJson({
        'id': line105,
        'code': '105',
        'name': 'Cala Cala – La Cancha',
        'color': '#0E6B55',
        'centralName': 'Central Cochabamba',
        'directions': [
          {'direction': 'Inbound', 'distanceM': null, 'toName': 'Cala Cala'},
        ],
      }),
    ];
    await _openLines(tester, harness);

    await tester.enterText(find.byKey(const ValueKey('lines-search')), 'cala');
    await tester.pump(const Duration(milliseconds: 300));
    await tester.pumpAndSettle();

    expect(harness.repository.calls, contains('search:cala'));
    expect(find.text('Hacia Cala Cala'), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('line-result-$line105')));
    await tester.pumpAndSettle();
    expect(find.byType(LineDetailScreen), findsOneWidget);
    expect(find.text('Vuelta · a Cala Cala'), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('explains the nearby section without a location', (tester) async {
    harness = AppHarness(
      location: FakeLocationGateway(
        access: const LocationAccess(
          permission: LocationPermissionState.denied,
        ),
      ),
    );
    await harness.pumpApp(tester);
    harness.container.read(routerProvider).go(AppRoutes.lines);
    await tester.pumpAndSettle();

    expect(find.byKey(const ValueKey('lines-no-origin')), findsOneWidget);
    await harness.unmount(tester);
  });
}
