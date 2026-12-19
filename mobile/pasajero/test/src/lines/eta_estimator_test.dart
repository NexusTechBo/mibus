import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/lines/eta_estimator.dart';
import 'package:mibus_pasajero/src/lines/live_line_state.dart';

const _route = 'route-a';

LiveBus _bus({
  String id = 'b1',
  int? progressM = 1000,
  double? speedKmh,
  double? avgSpeedKmh,
  String? routeId = _route,
  Duration updatedAt = Duration.zero,
}) => LiveBus(
  busId: id,
  lat: -17.39,
  lng: -66.15,
  recordedAt: DateTime.utc(2026, 12, 10, 14),
  updatedAt: updatedAt,
  speedKmh: speedKmh,
  avgSpeedKmh: avgSpeedKmh,
  progressM: progressM,
  routeId: routeId,
);

void main() {
  const estimator = EtaEstimator();

  EstimatedArrival? estimate(LiveBus bus, {Duration now = Duration.zero}) =>
      estimator.estimate(
        bus,
        routeId: _route,
        passengerProgressM: 2000,
        now: now,
      );

  group('EtaEstimator', () {
    test('uses the average speed like the backend', () {
      final arrival = estimate(_bus(avgSpeedKmh: 18, speedKmh: 40))!;

      expect(arrival.distanceM, 1000);
      expect(arrival.speedKmh, 18);
      expect(arrival.etaSeconds, 200);
    });

    test('falls back to the GPS speed and then to 10 km/h', () {
      expect(estimate(_bus(speedKmh: 36))!.etaSeconds, 100);
      expect(estimate(_bus())!.etaSeconds, 360);
    });

    test('clamps the speed between 10 and 60 km/h', () {
      expect(estimate(_bus(avgSpeedKmh: 2))!.speedKmh, 10);
      expect(estimate(_bus(avgSpeedKmh: 90))!.speedKmh, 60);
      expect(estimate(_bus(avgSpeedKmh: 90))!.etaSeconds, 60);
    });

    test('rounds the travel time up to the next second', () {
      expect(EtaEstimator.travelSeconds(1001, 36), 101);
      expect(EtaEstimator.travelSeconds(1000, 36), 100);
      expect(EtaEstimator.travelSeconds(-5, 36), 0);
    });

    test('subtracts the time since the update was received', () {
      final arrival = estimate(
        _bus(avgSpeedKmh: 18),
        now: const Duration(seconds: 50),
      )!;

      expect(arrival.etaSeconds, 150);
    });

    test('never returns a negative time', () {
      final arrival = estimate(
        _bus(avgSpeedKmh: 36, progressM: 1990),
        now: const Duration(seconds: 90),
      )!;

      expect(arrival.etaSeconds, 0);
    });

    test('skips buses on another route, without progress or far past', () {
      expect(estimate(_bus(routeId: 'route-b')), isNull);
      expect(estimate(_bus(routeId: null)), isNull);
      expect(estimate(_bus(progressM: null)), isNull);
      expect(estimate(_bus(progressM: 2101)), isNull);
      expect(estimate(_bus(progressM: 2500)), isNull);
    });

    test('keeps a bus that passed the passenger by up to 100 m', () {
      final atStop = estimate(_bus(progressM: 2000))!;
      final past = estimate(_bus(progressM: 2100))!;

      expect(atStop.passed, isTrue);
      expect(atStop.distanceM, 0);
      expect(atStop.etaSeconds, 0);
      expect(past.passed, isTrue);
      expect(past.distanceM, 100);
      expect(estimate(_bus(progressM: 1999))!.passed, isFalse);
    });

    test('drops a passing bus not updated in the last 2 minutes', () {
      expect(
        estimate(
          _bus(progressM: 2050),
          now: const Duration(minutes: 2, seconds: 1),
        ),
        isNull,
      );
    });

    test('skips buses not updated in the last 2 minutes', () {
      expect(estimate(_bus(), now: const Duration(minutes: 2)), isNotNull);
      expect(
        estimate(_bus(), now: const Duration(minutes: 2, seconds: 1)),
        isNull,
      );
    });

    test('sorts by time, then distance, then bus', () {
      final arrivals = estimator.estimateAll(
        [
          _bus(id: 'slow', progressM: 1500),
          _bus(id: 'fast', progressM: 500, avgSpeedKmh: 60),
          _bus(id: 'a-tie', progressM: 1500),
        ],
        routeId: _route,
        passengerProgressM: 2000,
        now: Duration.zero,
      );

      expect(arrivals.map((a) => a.bus.busId), ['fast', 'a-tie', 'slow']);
    });

    test('lists passing buses first, the farthest along on top', () {
      final arrivals = estimator.estimateAll(
        [
          _bus(id: 'coming', progressM: 1990, avgSpeedKmh: 60),
          _bus(id: 'just-passed', progressM: 2010),
          _bus(id: 'gone', progressM: 2080),
        ],
        routeId: _route,
        passengerProgressM: 2000,
        now: Duration.zero,
      );

      expect(arrivals.map((a) => a.bus.busId), [
        'gone',
        'just-passed',
        'coming',
      ]);
    });
  });
}
