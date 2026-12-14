import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/favorites/favorites.dart';
import 'package:mibus_pasajero/src/fares/fare_table.dart';

import '../fakes.dart';

const double _largeText = 1.3;

void _smallPhone(WidgetTester tester) {
  tester.view.devicePixelRatio = 2;
  tester.view.physicalSize = const Size(360 * 2, 640 * 2);
  addTearDown(tester.view.reset);
}

AppHarness _harness() {
  final harness = AppHarness();
  harness.repository.detail = lineDetailFixture(
    fares: fareTableJson(),
    scheduledFares: fareTableJson(effectiveFrom: '2026-12-15T04:00:00Z'),
  );
  harness.repository.buses = [
    liveBusFixture(busId: bus27, progressM: 0),
    liveBusFixture(busId: bus08, progressM: 2100),
  ];
  harness.store.values[favoritesKey] = {
    'lines': [
      {
        'id': line105,
        'code': '105',
        'name': 'Cala Cala – La Cancha',
        'color': '#0E6B55',
      },
    ],
    'places': {
      'home': {'lat': heroinas.lat, 'lng': heroinas.lng},
    },
  };
  harness.store.values[lastViewedLineKey] = line105;
  return harness;
}

Future<AppHarness> _start(WidgetTester tester) async {
  _smallPhone(tester);
  final harness = _harness();
  await harness.pumpApp(tester, textScale: _largeText);
  harness.location.emit(heroinas);
  await tester.pumpAndSettle();
  return harness;
}

Future<void> _scrollThrough(WidgetTester tester, Finder scrollable) async {
  for (var i = 0; i < 8; i++) {
    await tester.drag(scrollable, const Offset(0, -300));
    await tester.pumpAndSettle();
  }
}

void main() {
  testWidgets('Home fits at 130 % on a small phone', (tester) async {
    final harness = await _start(tester);

    expect(
      MediaQuery.textScalerOf(tester.element(find.text('MiBus'))).scale(10),
      13,
    );
    expect(find.byKey(const ValueKey('quick-chips')), findsOneWidget);
    expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);
    expect(tester.takeException(), isNull);
    await harness.unmount(tester);
  });

  testWidgets('line detail with an active alert fits at 130 %', (tester) async {
    final harness = await _start(tester);
    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineDetail(line105, Direction.outbound));
    await tester.pumpAndSettle();
    harness.feed.snapshot(line105, Direction.outbound, [
      busMovedFixture(progressM: 1000),
    ]);
    await tester.pump();
    await tester.scrollUntilVisible(
      find.byKey(const ValueKey('notify-me')),
      150,
      scrollable: find.descendant(
        of: find.byKey(const ValueKey('line-detail-list')),
        matching: find.byType(Scrollable),
      ),
    );
    await tester.tap(find.byKey(const ValueKey('notify-me')));
    await tester.pumpAndSettle();

    expect(find.byKey(const ValueKey('alert-active')), findsOneWidget);
    await _scrollThrough(
      tester,
      find.byKey(const ValueKey('line-detail-list')),
    );
    expect(tester.takeException(), isNull);
    await harness.unmount(tester);
  });

  testWidgets('Lines fits at 130 %', (tester) async {
    final harness = await _start(tester);
    harness.container.read(routerProvider).go(AppRoutes.lines);
    await tester.pumpAndSettle();

    expect(
      find.byKey(const ValueKey('favorite-line-$line105')),
      findsOneWidget,
    );
    await _scrollThrough(tester, find.byKey(const ValueKey('lines-sections')));
    expect(tester.takeException(), isNull);
    await harness.unmount(tester);
  });

  testWidgets('Fares stacks the table at 130 % and fits', (tester) async {
    final harness = await _start(tester);
    harness.container.read(routerProvider).go(AppRoutes.fares);
    await tester.pumpAndSettle();

    expect(find.text('Tramo'), findsNothing);
    expect(
      find.text(passengerCategoryLabel(api.PassengerCategory.senior)),
      findsWidgets,
    );
    await _scrollThrough(tester, find.byKey(const ValueKey('fares-list')));
    expect(tester.takeException(), isNull);
    await harness.unmount(tester);
  });

  testWidgets('Fares shows the grid at 100 %', (tester) async {
    _smallPhone(tester);
    final harness = _harness();
    await harness.pumpApp(tester);
    harness.container.read(routerProvider).go(AppRoutes.fares);
    await tester.pumpAndSettle();

    expect(find.text('Tramo'), findsWidgets);
    expect(tester.takeException(), isNull);
    await harness.unmount(tester);
  });

  testWidgets('About and the alert sheet fit at 130 %', (tester) async {
    final harness = await _start(tester);

    await tester.tap(find.byKey(const ValueKey('alerts-button')));
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('alert-sheet')), findsOneWidget);
    await tester.tapAt(const Offset(10, 10));
    await tester.pumpAndSettle();

    await tester.tap(find.byKey(const ValueKey('about-button')));
    await tester.pumpAndSettle();
    await _scrollThrough(tester, find.byKey(const ValueKey('about-list')));
    expect(tester.takeException(), isNull);
    await harness.unmount(tester);
  });
}
