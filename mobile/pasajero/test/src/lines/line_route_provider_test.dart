import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/lines/line_detail_provider.dart';
import 'package:mibus_pasajero/src/lines/line_eta_provider.dart';
import 'package:mibus_pasajero/src/lines/line_route_provider.dart';

import '../fakes.dart';

const String _routeV2 = '00000000-0000-0000-0000-0000000c0105';

Future<void> _openDetail(WidgetTester tester, AppHarness harness) async {
  await harness.pumpApp(tester);
  harness.location.emit(heroinas);
  await tester.pumpAndSettle();
  harness.container
      .read(routerProvider)
      .push(AppRoutes.lineDetail(line105, Direction.outbound));
  await tester.pumpAndSettle();
}

void main() {
  const key = (lineId: line105, direction: Direction.outbound);

  group('LineDetailData', () {
    final data = LineDetailData(detail: lineDetailFixture());

    test('finds the route by id before the direction', () {
      expect(data.routeFor(Direction.outbound, routeId: routeIn)?.id, routeIn);
    });

    test('falls back to the direction when the id is unknown', () {
      expect(
        data.routeFor(Direction.outbound, routeId: _routeV2)?.id,
        routeOut,
      );
      expect(data.routeFor(Direction.inbound)?.id, routeIn);
    });
  });

  testWidgets('uses the route of the arrival times', (tester) async {
    final harness = AppHarness();
    await _openDetail(tester, harness);

    final route = harness.container.read(lineRouteProvider(key));
    expect(route?.route.id, routeOut);
    expect(route?.matchedById, isTrue);
    expect(harness.repository.count('detail:'), 1);
    await harness.unmount(tester);
  });

  testWidgets('refreshes an old detail once when the route is unknown', (
    tester,
  ) async {
    final harness = AppHarness();
    harness.repository.eta = etaFixture(routeId: _routeV2);
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();
    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineDetail(line105, Direction.outbound));
    await tester.pump();
    expect(harness.repository.count('detail:'), 1);
    harness.repository.detail = lineDetailFixture(outboundRouteId: _routeV2);
    await tester.pumpAndSettle();

    final route = harness.container.read(lineRouteProvider(key));
    expect(route?.route.id, _routeV2);
    expect(route?.matchedById, isTrue);
    expect(harness.repository.count('detail:'), 2);
    await harness.unmount(tester);
  });

  testWidgets('keeps the direction route when the refresh does not help', (
    tester,
  ) async {
    final harness = AppHarness();
    harness.repository.eta = etaFixture(routeId: _routeV2);
    await _openDetail(tester, harness);
    harness.container.read(lineEtaProvider(key).notifier).refresh();
    await tester.pumpAndSettle();

    final route = harness.container.read(lineRouteProvider(key));
    expect(route?.route.id, routeOut);
    expect(route?.matchedById, isFalse);
    expect(harness.repository.count('detail:'), 2);
    expect(find.text('Recorrido'), findsOneWidget);
    await harness.unmount(tester);
  });
}
