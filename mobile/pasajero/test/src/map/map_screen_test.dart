import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_pasajero/src/map/map_screen.dart';
import 'package:mibus_pasajero/src/map/simulated_fleet.dart';

import '../fakes.dart';

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('feeds 50 simulated buses to the map once per second', (
    tester,
  ) async {
    await harness.pumpApp(tester, simulate: true);

    expect(harness.mapView.lastBuses, hasLength(50));
    expect(find.text('Mapa falso · 50 buses'), findsOneWidget);
    final first = harness.mapView.lastBuses;
    final buildsBefore = harness.mapView.builds.length;

    await tester.pump(SimulatedBusesController.tick);

    expect(harness.mapView.builds.length, buildsBefore + 1);
    final second = harness.mapView.lastBuses;
    expect(second, hasLength(50));
    expect(second.map((bus) => bus.id), first.map((bus) => bus.id));
    expect(second.first.position, isNot(first.first.position));

    await tester.pump(SimulatedBusesController.tick);
    expect(harness.mapView.builds.length, buildsBefore + 2);

    await harness.unmount(tester);
  });

  Finder tab(String label) => find.descendant(
    of: find.byType(NavigationBar),
    matching: find.text(label),
  );

  testWidgets('pauses the simulation while another tab is shown', (
    tester,
  ) async {
    await harness.pumpApp(tester, simulate: true);
    await tester.tap(tab('Líneas'));
    await tester.pumpAndSettle();
    final paused = harness.mapView.lastBuses;
    final buildsWhilePaused = harness.mapView.builds.length;

    await tester.pump(SimulatedBusesController.tick * 5);

    expect(harness.mapView.builds.length, buildsWhilePaused);

    await tester.tap(tab('Mapa'));
    await tester.pumpAndSettle();
    final resumedAt = harness.mapView.builds.length;
    await tester.pump(SimulatedBusesController.tick);

    expect(harness.mapView.builds.length, greaterThan(resumedAt));
    expect(
      harness.mapView.lastBuses.first.position,
      isNot(paused.first.position),
    );
    await harness.unmount(tester);
  });

  testWidgets('pauses the simulation while the app is in the background', (
    tester,
  ) async {
    await harness.pumpApp(tester, simulate: true);

    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.hidden);
    await tester.pump();
    final buildsWhileHidden = harness.mapView.builds.length;
    await tester.pump(SimulatedBusesController.tick * 5);

    expect(harness.mapView.builds.length, buildsWhileHidden);

    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
    tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
    await tester.pump();
    final resumedAt = harness.mapView.builds.length;
    await tester.pump(SimulatedBusesController.tick);

    expect(harness.mapView.builds.length, greaterThan(resumedAt));
    await harness.unmount(tester);
  });

  testWidgets('shows the simulation badge only when asked', (tester) async {
    await harness.pumpApp(tester);
    expect(find.byKey(const ValueKey('simulation-badge')), findsOneWidget);
    await harness.unmount(tester);

    await harness.pumpScreen(
      tester,
      const MapScreen(showSimulationBadge: false),
    );

    expect(find.byKey(const ValueKey('simulation-badge')), findsNothing);
    expect(find.byKey(const ValueKey('map-attribution')), findsOneWidget);
  });
}
