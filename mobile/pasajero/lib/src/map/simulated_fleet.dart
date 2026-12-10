import 'dart:async';
import 'dart:math';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../app/activity.dart';
import '../app/routes.dart';
import 'bus_map_view.dart';
import 'map_config.dart';

const double _metersPerDegreeLat = 111320;

final class _SimulatedBus {
  _SimulatedBus({
    required this.id,
    required this.label,
    required this.lat,
    required this.lng,
    required this.heading,
    required this.speedMps,
  });

  final String id;
  final String label;
  double lat;
  double lng;
  double heading;
  final double speedMps;
}

final class SimulatedFleet {
  SimulatedFleet({
    required this.center,
    this.count = 50,
    this.radiusM = 3500,
    int seed = 105,
  }) : _random = Random(seed) {
    for (var i = 0; i < count; i++) {
      final distance = radiusM * sqrt(_random.nextDouble());
      final bearing = _random.nextDouble() * 2 * pi;
      final (lat, lng) = _offset(center.lat, center.lng, distance, bearing);
      _buses.add(
        _SimulatedBus(
          id: 'sim-${i + 1}',
          label: '${i + 1}',
          lat: lat,
          lng: lng,
          heading: _random.nextDouble() * 2 * pi,
          speedMps: 4 + _random.nextDouble() * 7,
        ),
      );
    }
  }

  final GeoPoint center;

  final int count;

  final double radiusM;

  final Random _random;
  final List<_SimulatedBus> _buses = [];

  List<MapBus> get buses => List.unmodifiable([
    for (final bus in _buses)
      MapBus(
        id: bus.id,
        position: (lat: bus.lat, lng: bus.lng),
        label: bus.label,
      ),
  ]);

  void advance(Duration elapsed) {
    final seconds = elapsed.inMicroseconds / Duration.microsecondsPerSecond;
    if (seconds <= 0) return;
    for (final bus in _buses) {
      if (distanceFromCenterM(bus.lat, bus.lng) > radiusM) {
        bus.heading = _bearingTo(bus.lat, bus.lng, center.lat, center.lng);
      } else {
        bus.heading += (_random.nextDouble() - 0.5) * 0.3;
      }
      final (lat, lng) = _offset(
        bus.lat,
        bus.lng,
        bus.speedMps * seconds,
        bus.heading,
      );
      bus
        ..lat = lat
        ..lng = lng;
    }
  }

  double distanceFromCenterM(double lat, double lng) {
    final dy = (lat - center.lat) * _metersPerDegreeLat;
    final dx =
        (lng - center.lng) * _metersPerDegreeLat * cos(center.lat * pi / 180);
    return sqrt(dx * dx + dy * dy);
  }
}

(double, double) _offset(
  double lat,
  double lng,
  double distanceM,
  double bearing,
) {
  final dLat = distanceM * cos(bearing) / _metersPerDegreeLat;
  final dLng =
      distanceM * sin(bearing) / (_metersPerDegreeLat * cos(lat * pi / 180));
  return (lat + dLat, lng + dLng);
}

double _bearingTo(double fromLat, double fromLng, double toLat, double toLng) {
  final dy = toLat - fromLat;
  final dx = (toLng - fromLng) * cos(fromLat * pi / 180);
  return atan2(dx, dy);
}

final simulatedBusesProvider =
    NotifierProvider.autoDispose<SimulatedBusesController, List<MapBus>>(
      SimulatedBusesController.new,
    );

class SimulatedBusesController extends Notifier<List<MapBus>> {
  static const Duration tick = Duration(seconds: 1);

  @override
  List<MapBus> build() {
    final fleet = SimulatedFleet(center: cochabambaCenter);
    Timer? timer;
    void setRunning(bool running) {
      if (!running) {
        timer?.cancel();
        timer = null;
        return;
      }
      timer ??= Timer.periodic(tick, (_) {
        fleet.advance(tick);
        state = fleet.buses;
      });
    }

    ref.listen(
      routeActiveProvider(AppRoutes.map),
      (_, active) => setRunning(active),
      fireImmediately: true,
    );
    ref.onDispose(() => timer?.cancel());
    return fleet.buses;
  }
}
