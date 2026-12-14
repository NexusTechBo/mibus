import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/favorites/favorites.dart';
import 'package:mibus_pasajero/src/fares/fares_screen.dart';
import 'package:mibus_pasajero/src/lines/line_detail_screen.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';

import '../fakes.dart';
import '../provider_harness.dart';

const String lineE = '00000000-0000-0000-0000-00000000000e';

Future<void> _openFares(
  WidgetTester tester,
  AppHarness harness, {
  String path = AppRoutes.fares,
}) async {
  await harness.pumpApp(tester);
  harness.location.emit(heroinas);
  await tester.pumpAndSettle();
  harness.container.read(routerProvider).go(path);
  await tester.pumpAndSettle();
}

Uri _location(AppHarness harness) => harness.container
    .read(routerProvider)
    .routerDelegate
    .currentConfiguration
    .uri;

void main() {
  late AppHarness harness;

  setUp(() {
    harness = AppHarness();
    harness.repository.detail = lineDetailFixture(
      fares: fareTableJson(),
      scheduledFares: fareTableJson(
        version: 4,
        effectiveFrom: '2026-12-15T04:00:00Z',
        general: 350,
      ),
    );
    harness.repository.buses = [
      liveBusFixture(busId: bus27, progressM: 0),
      liveBusFixture(busId: bus08, progressM: 2100),
      liveBusFixture(busId: '${bus08}9', progressM: 4200),
    ];
  });

  testWidgets('asks to choose a line when none was viewed', (tester) async {
    await _openFares(tester, harness);

    expect(find.byKey(const ValueKey('fares-no-line')), findsOneWidget);
    expect(find.text('Elige una línea para ver sus tarifas.'), findsOneWidget);
    expect(find.text(payOnBoardText), findsOneWidget);
    expect(harness.repository.count('detail:'), 0);
    await harness.unmount(tester);
  });

  testWidgets('shows the fare table of the last viewed line', (tester) async {
    harness.store.values[lastViewedLineKey] = line105;
    await _openFares(tester, harness);

    expect(find.text('Línea 105 · Cala Cala – La Cancha'), findsOneWidget);
    expect(
      find.text('Vigente desde el 1 de diciembre de 2026'),
      findsOneWidget,
    );
    expect(find.text('Dentro de Cochabamba'), findsWidgets);
    expect(find.text('Cochabamba ↔ Quillacollo'), findsWidgets);
    expect(find.text('Bs 3,00'), findsOneWidget);
    expect(find.text('Bs 1,50'), findsOneWidget);
    expect(find.text('Bs —'), findsWidgets);
    expect(find.text('Estudiante: 50 % menos que la General.'), findsOneWidget);
    expect(find.text(cardHoldersText), findsOneWidget);
    expect(
      find.text('Desde el 15 de diciembre de 2026: nuevas tarifas.'),
      findsOneWidget,
    );
    expect(
      find.textContaining('Estás en Cochabamba. Es una sugerencia'),
      findsOneWidget,
    );
    expect(
      harness.repository.calls,
      contains('quote:$line105:-17.392,-66.156'),
    );
    expect(find.text('Horario'), findsNothing);

    await tester.scrollUntilVisible(find.text('Bs 3,50'), 200);
    await tester.scrollUntilVisible(find.text(payOnBoardText), 200);
    expect(find.text('cada ~7 min aprox.'), findsOneWidget);
    expect(
      find.descendant(
        of: find.byKey(const ValueKey('service-buses')),
        matching: find.text('3'),
      ),
      findsOneWidget,
    );
    expect(harness.repository.count('buses:'), 1);
    await harness.unmount(tester);
  });

  testWidgets('opens the line from the query and remembers it', (tester) async {
    await _openFares(tester, harness, path: AppRoutes.faresFor(line105));

    expect(find.text('Línea 105 · Cala Cala – La Cancha'), findsOneWidget);
    expect(harness.store.values[lastViewedLineKey], line105);
    await harness.unmount(tester);
  });

  testWidgets('follows the line viewed last in the detail', (tester) async {
    await _openFares(tester, harness, path: AppRoutes.faresFor(line105));

    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineDetail(lineE, Direction.outbound));
    await tester.pumpAndSettle();
    expect(harness.store.values[lastViewedLineKey], lineE);

    harness.container.read(routerProvider).pop();
    await tester.pumpAndSettle();
    expect(harness.repository.calls, contains('quote:$lineE:-17.392,-66.156'));
    await harness.unmount(tester);
  });

  testWidgets('quotes the zone again only when the app is back', (
    tester,
  ) async {
    harness.store.values[lastViewedLineKey] = line105;
    await _openFares(tester, harness);
    expect(harness.repository.count('quote:'), 1);

    sendToBackground(tester);
    await tester.pump();
    harness.container.read(pickedOriginProvider.notifier).pick((
      lat: -17.3700,
      lng: -66.1700,
    ));
    await tester.pump();

    expect(harness.repository.count('quote:'), 1);

    bringToForeground(tester);
    await tester.pumpAndSettle();
    expect(harness.repository.calls, contains('quote:$line105:-17.37,-66.17'));
    await harness.unmount(tester);
  });

  testWidgets('shows a dash when there are not enough buses', (tester) async {
    harness.store.values[lastViewedLineKey] = line105;
    harness.repository.buses = [
      liveBusFixture(busId: bus27, progressM: 0),
      liveBusFixture(busId: 'bus-28', progressM: 2100),
    ];
    await _openFares(tester, harness);

    await tester.scrollUntilVisible(find.text(payOnBoardText), 200);
    expect(
      find.descendant(
        of: find.byKey(const ValueKey('service-frequency')),
        matching: find.text('—'),
      ),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });

  testWidgets('says when the live location is unavailable', (tester) async {
    harness.store.values[lastViewedLineKey] = line105;
    harness.repository.busesError = const ApiProblem(status: 503);
    await _openFares(tester, harness);

    await tester.scrollUntilVisible(find.text(payOnBoardText), 200);
    expect(
      find.text('La ubicación de los buses no está disponible por ahora.'),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });

  testWidgets('warns when the line has no published fares', (tester) async {
    harness.store.values[lastViewedLineKey] = line105;
    harness.repository.detail = lineDetailFixture();
    await _openFares(tester, harness);

    expect(find.byKey(const ValueKey('fares-none')), findsOneWidget);
    expect(harness.repository.count('quote:'), 0);
    await harness.unmount(tester);
  });

  testWidgets('changes the line with the picker', (tester) async {
    harness.store.values[lastViewedLineKey] = line105;
    harness.store.values[favoritesKey] = {
      'lines': [
        {
          'id': lineE,
          'code': 'E',
          'name': 'Centro – Quillacollo',
          'color': '#7A5AF8',
        },
      ],
    };
    await _openFares(tester, harness);

    await tester.tap(find.byKey(const ValueKey('change-line')));
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('line-picker')), findsOneWidget);

    await tester.tap(find.byKey(const ValueKey('picker-favorite-$lineE')));
    await tester.pumpAndSettle();

    expect(_location(harness).queryParameters['linea'], lineE);
    expect(harness.store.values[lastViewedLineKey], lineE);
    expect(harness.repository.calls, contains('detail:$lineE'));
    await harness.unmount(tester);
  });

  testWidgets('opens the live line in its first published direction', (
    tester,
  ) async {
    harness.store.values[lastViewedLineKey] = line105;
    harness.repository.detail = lineDetailFixture(
      fares: fareTableJson(),
      inboundFirst: true,
    );
    await _openFares(tester, harness);

    await tester.scrollUntilVisible(find.text(payOnBoardText), 200);
    await tester.drag(
      find.byKey(const ValueKey('fares-list')),
      const Offset(0, -400),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const ValueKey('open-line-detail')));
    await tester.pumpAndSettle();

    expect(find.byType(LineDetailScreen), findsOneWidget);
    expect(
      tester
          .widget<LineDetailScreen>(find.byType(LineDetailScreen))
          .initialDirection,
      Direction.inbound,
    );
    await harness.unmount(tester);
  });
}
