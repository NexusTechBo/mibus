import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_pasajero/src/lines/line_detail_screen.dart';
import 'package:mibus_pasajero/src/location/location_gateway.dart';

import '../fakes.dart';

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('lists the nearby lines and marks their next bus on the map', (
    tester,
  ) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    expect(find.text('Líneas cerca de ti'), findsOneWidget);
    expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);
    expect(
      find.textContaining('3 min · a 120 m · hacia La Cancha'),
      findsOneWidget,
    );
    expect(harness.repository.count('arrivals:'), 1);

    final map = harness.mapView.last;
    expect(map.userLocation, heroinas);
    expect(map.buses.single.id, line105);
    expect(map.buses.single.label, '105');
    await harness.unmount(tester);
  });

  testWidgets('opens the line detail from a nearby line', (tester) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const ValueKey('nearby-$line105')));
    await tester.pumpAndSettle();

    expect(find.byType(LineDetailScreen), findsOneWidget);
    expect(find.text('Línea 105'), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('asks for the location when it is denied', (tester) async {
    harness = AppHarness(
      location: FakeLocationGateway(
        access: const LocationAccess(
          permission: LocationPermissionState.denied,
        ),
      ),
    );
    harness.location.afterRequest = const LocationAccess(
      permission: LocationPermissionState.granted,
    );
    await harness.pumpApp(tester);

    expect(find.byKey(const ValueKey('no-origin')), findsOneWidget);
    expect(
      find.text(
        'Permite el acceso a tu ubicación para ver las líneas cerca de ti.',
      ),
      findsOneWidget,
    );
    expect(harness.repository.count('arrivals:'), 0);

    await tester.tap(find.byKey(const ValueKey('allow-location')));
    await tester.pumpAndSettle();
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    expect(harness.location.requests, 1);
    expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('searches lines after the debounce', (tester) async {
    harness.repository.searchResults = [
      api.PublicLineSummaryResponse.fromJson({
        'id': line105,
        'code': '105',
        'name': 'Cala Cala – La Cancha',
        'color': '#0E6B55',
        'centralName': 'Central Cochabamba',
        'directions': [
          {'direction': 'Outbound', 'distanceM': null, 'toName': 'La Cancha'},
          {'direction': 'Inbound', 'distanceM': null, 'toName': 'Cala Cala'},
        ],
      }),
    ];
    await harness.pumpApp(tester);

    await tester.enterText(find.byKey(const ValueKey('line-search')), 'can');
    await tester.pump(const Duration(milliseconds: 100));
    expect(harness.repository.count('search:'), 0);

    await tester.pump(const Duration(milliseconds: 300));
    await tester.pumpAndSettle();

    expect(harness.repository.calls, contains('search:can'));
    expect(
      find.byKey(const ValueKey('search-result-$line105')),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });

  testWidgets('asks to turn on the location when the stream fails', (
    tester,
  ) async {
    await harness.pumpApp(tester);
    harness.location.access = const LocationAccess(
      permission: LocationPermissionState.granted,
      serviceEnabled: false,
    );
    harness.location.fixes.addError(Exception('servicio apagado'));
    await tester.pumpAndSettle();

    expect(
      find.text(
        'Enciende la ubicación del celular para ver las líneas cerca de ti.',
      ),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });
}
