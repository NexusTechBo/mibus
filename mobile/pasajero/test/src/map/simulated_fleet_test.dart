import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/map/map_config.dart';
import 'package:mibus_pasajero/src/map/simulated_fleet.dart';

void main() {
  group('SimulatedFleet', () {
    SimulatedFleet fleet() => SimulatedFleet(center: cochabambaCenter);

    test('starts with 50 labelled buses inside the radius', () {
      final simulated = fleet();
      final buses = simulated.buses;

      expect(buses, hasLength(50));
      expect(buses.map((bus) => bus.id).toSet(), hasLength(50));
      expect(buses.first.label, '1');
      expect(buses.last.label, '50');
      for (final bus in buses) {
        expect(
          simulated.distanceFromCenterM(bus.position.lat, bus.position.lng),
          lessThanOrEqualTo(simulated.radiusM + 1),
        );
      }
    });

    test('is deterministic for the same seed', () {
      final a = fleet()..advance(const Duration(seconds: 10));
      final b = fleet()..advance(const Duration(seconds: 10));

      expect(a.buses, b.buses);
    });

    test('moves every bus between 4 and 11 m per second', () {
      final simulated = fleet();
      final before = simulated.buses;

      simulated.advance(const Duration(seconds: 1));

      final after = simulated.buses;
      for (var i = 0; i < before.length; i++) {
        final moved = _distanceM(before[i].position, after[i].position);
        expect(moved, inInclusiveRange(3.9, 11.1), reason: before[i].id);
      }
    });

    test('does not move without elapsed time', () {
      final simulated = fleet();
      final before = simulated.buses;

      simulated.advance(Duration.zero);

      expect(simulated.buses, before);
    });

    test('keeps the buses around the city after an hour', () {
      final simulated = fleet();
      for (var second = 0; second < 3600; second++) {
        simulated.advance(const Duration(seconds: 1));
      }

      for (final bus in simulated.buses) {
        expect(
          simulated.distanceFromCenterM(bus.position.lat, bus.position.lng),
          lessThan(simulated.radiusM + 200),
          reason: bus.id,
        );
      }
    });

    test('returns a list that cannot be modified', () {
      expect(() => fleet().buses.clear(), throwsUnsupportedError);
    });
  });
}

double _distanceM(({double lat, double lng}) a, ({double lat, double lng}) b) {
  final fleet = SimulatedFleet(center: a, count: 0);
  return fleet.distanceFromCenterM(b.lat, b.lng);
}
