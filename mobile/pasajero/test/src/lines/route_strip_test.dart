import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/lines/live_line_provider.dart';
import 'package:mibus_pasajero/src/lines/live_line_state.dart';
import 'package:mibus_pasajero/src/lines/route_strip.dart';

import '../fakes.dart';

LiveBusView _view(String busId, {int? progressM, String? routeId}) =>
    LiveBusView(
      bus: LiveBus(
        busId: busId,
        lat: -17.39,
        lng: -66.15,
        recordedAt: DateTime.utc(2026, 12, 10, 14),
        updatedAt: Duration.zero,
        progressM: progressM,
        routeId: routeId,
      ),
      sinceUpdate: Duration.zero,
      stale: false,
    );

void main() {
  test('places only buses with progress on the shown route', () {
    final route = lineDetailFixture().routes.first;
    final rows = buildRouteStrip(
      route,
      buses: [
        _view('on-route', progressM: 2000, routeId: routeOut),
        _view('unknown-route', progressM: 500),
        _view('other-version', progressM: 2000, routeId: 'route-v2'),
        _view('off-route', routeId: routeOut),
      ],
    );

    final placed = [
      for (final row in rows)
        for (final view in row.buses) view.bus.busId,
    ];
    expect(placed, unorderedEquals(['on-route', 'unknown-route']));
  });
}
