import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_pasajero/src/fares/fares_screen.dart';
import 'package:mibus_pasajero/src/lines/lines_screen.dart';
import 'package:mibus_pasajero/src/map/map_config.dart';
import 'package:mibus_pasajero/src/home/home_screen.dart';

import '../fakes.dart';

Finder _tab(String label) =>
    find.descendant(of: find.byType(NavigationBar), matching: find.text(label));

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('is called MiBus and speaks es-BO with the passenger theme', (
    tester,
  ) async {
    await harness.pumpApp(tester);

    final app = tester.widget<MaterialApp>(find.byType(MaterialApp));
    expect(app.title, 'MiBus');
    expect(app.debugShowCheckedModeBanner, isFalse);
    expect(app.locale, const Locale('es', 'BO'));
    expect(
      app.theme!.filledButtonTheme.style!.minimumSize!.resolve({}),
      const Size(44, 44),
    );
  });

  testWidgets('shows the Mapa, Líneas and Tarifas tabs without Perfil', (
    tester,
  ) async {
    await harness.pumpApp(tester);

    final bar = tester.widget<NavigationBar>(find.byType(NavigationBar));
    expect(bar.destinations, hasLength(3));
    expect(_tab('Mapa'), findsOneWidget);
    expect(_tab('Líneas'), findsOneWidget);
    expect(_tab('Tarifas'), findsOneWidget);
    expect(find.text('Perfil'), findsNothing);
  });

  testWidgets('starts on the map with the attribution', (tester) async {
    await harness.pumpApp(tester);

    expect(find.byType(HomeScreen), findsOneWidget);
    expect(
      tester.widget<NavigationBar>(find.byType(NavigationBar)).selectedIndex,
      0,
    );
    expect(harness.mapView.last.config.center, cochabambaCenter);
    expect(harness.mapView.last.config.styleUrl, mapStyleUrl);
    expect(find.textContaining(openStreetMapAttribution), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('switches to Líneas and Tarifas and back to the map', (
    tester,
  ) async {
    await harness.pumpApp(tester);

    await tester.tap(_tab('Líneas'));
    await tester.pumpAndSettle();
    expect(find.byType(LinesScreen), findsOneWidget);
    expect(find.byType(HomeScreen), findsNothing);

    await tester.tap(_tab('Tarifas'));
    await tester.pumpAndSettle();
    expect(find.byType(FaresScreen), findsOneWidget);
    expect(find.text('El pasaje se paga al chofer al subir.'), findsOneWidget);

    await tester.tap(_tab('Mapa'));
    await tester.pumpAndSettle();
    expect(find.byType(HomeScreen), findsOneWidget);
    expect(
      tester.widget<NavigationBar>(find.byType(NavigationBar)).selectedIndex,
      0,
    );
  });

  testWidgets('keeps every tab at least 44 dp tall', (tester) async {
    await harness.pumpApp(tester);

    for (final label in ['Mapa', 'Líneas', 'Tarifas']) {
      final destination = find.ancestor(
        of: _tab(label),
        matching: find.byType(NavigationDestination),
      );
      expect(
        tester.getSize(destination).height,
        greaterThanOrEqualTo(44),
        reason: label,
      );
    }
  });
}
