import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/fares/frequency_estimator.dart';

FrequencySample _bus(
  int progressM, {
  String direction = 'Outbound',
  String? routeId = 'route-out',
  double? avgSpeedKmh = 18,
  double? speedKmh,
}) => FrequencySample(
  direction: direction,
  routeId: routeId,
  progressM: progressM,
  avgSpeedKmh: avgSpeedKmh,
  speedKmh: speedKmh,
);

void main() {
  const estimator = FrequencyEstimator();

  test('needs at least three buses on the same route and direction', () {
    expect(estimator.estimate([]), isNull);
    expect(estimator.estimate([_bus(1000)]), isNull);
    expect(estimator.estimate([_bus(1000), _bus(3100)]), isNull);
    expect(
      estimator.estimate([
        _bus(1000),
        _bus(3100),
        _bus(2000, direction: 'Inbound', routeId: 'route-in'),
      ]),
      isNull,
    );
    expect(
      estimator.estimate([
        _bus(1000),
        _bus(3100),
        _bus(5200, routeId: 'route-out-v2'),
      ]),
      isNull,
    );
    expect(formatFrequency(null), '—');
  });

  test('turns the gaps between buses into time at the trailing speed', () {
    final headway = estimator.estimate([_bus(3100), _bus(1000), _bus(5200)]);

    expect(headway, const Duration(seconds: 420));
    expect(formatFrequency(headway), 'cada ~7 min aprox.');
  });

  test('uses the median gap so a bunched pair does not dominate', () {
    final headway = estimator.estimate([
      _bus(0),
      _bus(2100),
      _bus(2200),
      _bus(4300),
    ]);

    expect(headway, const Duration(seconds: 420));
  });

  test('combines the gaps of both directions', () {
    final headway = estimator.estimate([
      _bus(0),
      _bus(1500),
      _bus(3000),
      _bus(500, direction: 'Inbound', routeId: 'route-in'),
      _bus(3500, direction: 'Inbound', routeId: 'route-in'),
      _bus(6500, direction: 'Inbound', routeId: 'route-in'),
    ]);

    expect(headway, const Duration(seconds: 450));
  });

  test('ignores a direction with fewer than three buses', () {
    final headway = estimator.estimate([
      _bus(0),
      _bus(1500),
      _bus(3000),
      _bus(500, direction: 'Inbound', routeId: 'route-in'),
      _bus(3500, direction: 'Inbound', routeId: 'route-in'),
    ]);

    expect(headway, const Duration(seconds: 300));
  });

  test('ignores buses without progress or route and clamps the speed', () {
    final headway = estimator.estimate([
      _bus(0, avgSpeedKmh: null, speedKmh: 2),
      _bus(1000, avgSpeedKmh: null, speedKmh: 90),
      _bus(2000),
      const FrequencySample(direction: 'Outbound', routeId: 'route-out'),
      _bus(500, routeId: null),
    ]);

    expect(headway, const Duration(seconds: 210));
  });

  test('rounds to at least one minute', () {
    expect(formatFrequency(const Duration(seconds: 20)), 'cada ~1 min aprox.');
    expect(formatFrequency(const Duration(seconds: 89)), 'cada ~1 min aprox.');
    expect(formatFrequency(const Duration(seconds: 90)), 'cada ~2 min aprox.');
  });
}
