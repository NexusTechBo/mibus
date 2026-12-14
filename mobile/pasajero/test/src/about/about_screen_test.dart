import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_pasajero/src/about/about_screen.dart';
import 'package:mibus_pasajero/src/map/map_config.dart';

import '../fakes.dart';

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  Future<void> openAbout(WidgetTester tester) async {
    await harness.pumpApp(tester);
    await tester.tap(find.byKey(const ValueKey('about-button')));
    await tester.pumpAndSettle();
  }

  testWidgets('shows the version and the privacy note', (tester) async {
    await openAbout(tester);

    expect(find.byType(AboutScreen), findsOneWidget);
    expect(find.text('Versión 0.1.0 (1)'), findsOneWidget);
    expect(find.text(privacyText), findsOneWidget);
    expect(find.text(localDataText), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('opens the map attributions in the browser', (tester) async {
    await openAbout(tester);

    await tester.ensureVisible(find.text('© Colaboradores de OpenStreetMap'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('© Colaboradores de OpenStreetMap'));
    await tester.pumpAndSettle();
    expect(harness.urls.opened, [
      Uri.parse('https://www.openstreetmap.org/copyright'),
    ]);

    harness.urls.result = false;
    await tester.ensureVisible(find.text('OpenFreeMap'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('OpenFreeMap'));
    await tester.pumpAndSettle();
    expect(
      find.text('No se pudo abrir https://openfreemap.org/'),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });

  testWidgets('opens the software licenses', (tester) async {
    await openAbout(tester);

    await tester.scrollUntilVisible(
      find.byKey(const ValueKey('open-licenses')),
      200,
    );
    await tester.tap(find.byKey(const ValueKey('open-licenses')));
    await tester.pumpAndSettle();

    expect(find.byType(LicensePage), findsOneWidget);
    await harness.unmount(tester);
  });

  testWidgets('the map attribution opens About', (tester) async {
    await harness.pumpApp(tester);

    await tester.tap(find.byKey(const ValueKey('map-attribution')));
    await tester.pumpAndSettle();

    expect(find.byType(AboutScreen), findsOneWidget);
    await harness.unmount(tester);
  });

  test('only credits OpenStreetMap with another map style', () {
    expect(
      attributionLinksFor(openFreeMapPositronStyleUrl).map((l) => l.label),
      ['OpenFreeMap', '© OpenMapTiles', '© Colaboradores de OpenStreetMap'],
    );
    expect(
      attributionLinksFor('https://tiles.example.org/style.json')
          .map((l) => l.label),
      ['© Colaboradores de OpenStreetMap'],
    );
  });
}
