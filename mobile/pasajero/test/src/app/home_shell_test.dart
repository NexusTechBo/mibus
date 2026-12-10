import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/fares/fares_screen.dart';
import 'package:mibus_pasajero/src/lines/lines_screen.dart';
import 'package:mibus_pasajero/src/map/map_config.dart';
import 'package:mibus_pasajero/src/map/map_screen.dart';
import 'package:mibus_pasajero/src/poc/poc_screen.dart';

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

  testWidgets('starts on the map with the buses and the attribution', (
    tester,
  ) async {
    await harness.pumpApp(tester);

    expect(find.byType(MapScreen), findsOneWidget);
    expect(
      tester.widget<NavigationBar>(find.byType(NavigationBar)).selectedIndex,
      0,
    );
    expect(find.text('Mapa falso · 2 buses'), findsOneWidget);
    expect(harness.mapView.lastBuses, fixedBuses);
    expect(harness.mapView.lastConfig!.center, cochabambaCenter);
    expect(harness.mapView.lastConfig!.styleUrl, mapStyleUrl);
    expect(find.textContaining(openStreetMapAttribution), findsOneWidget);
    expect(find.text('Prueba del mapa · 2 buses simulados'), findsOneWidget);
  });

  testWidgets('switches to Líneas and Tarifas and back to the map', (
    tester,
  ) async {
    await harness.pumpApp(tester);

    await tester.tap(_tab('Líneas'));
    await tester.pumpAndSettle();
    expect(find.byType(LinesScreen), findsOneWidget);
    expect(find.byType(MapScreen), findsNothing);

    await tester.tap(_tab('Tarifas'));
    await tester.pumpAndSettle();
    expect(find.byType(FaresScreen), findsOneWidget);
    expect(find.text('El pasaje se paga al chofer al subir.'), findsOneWidget);

    await tester.tap(_tab('Mapa'));
    await tester.pumpAndSettle();
    expect(find.byType(MapScreen), findsOneWidget);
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

  testWidgets('opens the real time proof of concept on /dev', (tester) async {
    await harness.pumpApp(tester);
    await tester.tap(_tab('Líneas'));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const ValueKey('open-dev')));
    await tester.pumpAndSettle();

    expect(find.byType(PocScreen), findsOneWidget);
    expect(find.text('Línea 105 · Ida'), findsOneWidget);
    expect(harness.feeds, hasLength(1));

    await tester.tap(find.byType(BackButton));
    await tester.pumpAndSettle();

    expect(find.byType(LinesScreen), findsOneWidget);
    expect(harness.feeds.single.disposed, isTrue);
    await harness.unmount(tester);
  });

  testWidgets('hides the developer tools when asked', (tester) async {
    await tester.pumpWidget(
      MaterialApp(
        theme: buildMiBusTheme(MiBusThemeMetrics.passenger),
        home: const LinesScreen(showDevTools: false),
      ),
    );

    expect(find.byKey(const ValueKey('open-dev')), findsNothing);
  });
}
