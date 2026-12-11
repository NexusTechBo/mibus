import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/map/bus_map_view.dart';

import '../fakes.dart';

void main() {
  test('routes with the same id are equal regardless of the list', () {
    const a = MapRoute(
      id: routeOut,
      points: [(lat: 1, lng: 2)],
      color: Colors.green,
    );
    const b = MapRoute(id: routeOut, points: [], color: Colors.green);
    const c = MapRoute(points: [(lat: 1, lng: 2)], color: Colors.green);
    const d = MapRoute(points: [(lat: 1, lng: 2)], color: Colors.green);

    expect(a, b);
    expect(a.hashCode, b.hashCode);
    expect(c, d);
    expect(a == c, isFalse);
  });

  testWidgets('keeps the same route while buses move', (tester) async {
    final harness = AppHarness();
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();
    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineMap(line105, Direction.outbound));
    await tester.pumpAndSettle();

    harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
    await tester.pump();
    final before = harness.mapView.last;
    harness.feed.lineMoved(
      line105,
      Direction.outbound,
      LineBusMoved(
        busId: bus27,
        lat: -17.392,
        lng: -66.152,
        recordedAt: DateTime.utc(2026, 12, 10, 14, 0, 10),
        progressM: 2800,
        routeId: routeOut,
      ),
    );
    await tester.pump();
    final after = harness.mapView.last;

    expect(before.route?.id, routeOut);
    expect(identical(before.route, after.route), isTrue);
    expect(after.buses.single.position, (lat: -17.392, lng: -66.152));
    expect(find.text('Línea 105 · Ida'), findsOneWidget);
    await harness.unmount(tester);
  });
}
