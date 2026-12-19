import 'live_line_state.dart';

final class EstimatedArrival {
  const EstimatedArrival({
    required this.bus,
    required this.distanceM,
    required this.etaSeconds,
    required this.speedKmh,
    this.passed = false,
  });

  final LiveBus bus;

  final int distanceM;

  final int etaSeconds;

  final double speedKmh;

  final bool passed;
}

final class EtaEstimator {
  const EtaEstimator({
    this.minSpeedKmh = 10,
    this.maxSpeedKmh = 60,
    this.maxAge = const Duration(minutes: 2),
    this.passingToleranceM = 100,
  });

  final double minSpeedKmh;

  final double maxSpeedKmh;

  final Duration maxAge;

  final int passingToleranceM;

  double speedKmhFor(LiveBus bus) =>
      (bus.avgSpeedKmh ?? bus.speedKmh ?? minSpeedKmh)
          .clamp(minSpeedKmh, maxSpeedKmh)
          .toDouble();

  static int travelSeconds(int distanceM, double speedKmh) {
    final seconds = (distanceM < 0 ? 0 : distanceM) / (speedKmh / 3.6);
    return (_round6(seconds)).ceil();
  }

  EstimatedArrival? estimate(
    LiveBus bus, {
    required String routeId,
    required int passengerProgressM,
    required Duration now,
  }) {
    final progress = bus.progressM;
    if (bus.routeId != routeId || progress == null) return null;
    final sinceUpdate = now - bus.updatedAt;
    if (sinceUpdate > maxAge) return null;
    final speed = speedKmhFor(bus);
    if (progress >= passengerProgressM) {
      final pastBy = progress - passengerProgressM;
      if (pastBy > passingToleranceM) return null;
      return EstimatedArrival(
        bus: bus,
        distanceM: pastBy,
        etaSeconds: 0,
        speedKmh: speed,
        passed: true,
      );
    }
    final distance = passengerProgressM - progress;
    final elapsed = sinceUpdate.isNegative ? 0 : sinceUpdate.inSeconds;
    final eta = travelSeconds(distance, speed) - elapsed;
    return EstimatedArrival(
      bus: bus,
      distanceM: distance,
      etaSeconds: eta < 0 ? 0 : eta,
      speedKmh: speed,
    );
  }

  List<EstimatedArrival> estimateAll(
    Iterable<LiveBus> buses, {
    required String routeId,
    required int passengerProgressM,
    required Duration now,
  }) => [
    for (final bus in buses)
      ?estimate(
        bus,
        routeId: routeId,
        passengerProgressM: passengerProgressM,
        now: now,
      ),
  ]..sort(compareArrivals);

  static int compareArrivals(EstimatedArrival a, EstimatedArrival b) {
    if (a.passed != b.passed) return a.passed ? -1 : 1;
    if (a.passed) {
      final byPastDistance = b.distanceM.compareTo(a.distanceM);
      if (byPastDistance != 0) return byPastDistance;
      return a.bus.busId.compareTo(b.bus.busId);
    }
    final byEta = a.etaSeconds.compareTo(b.etaSeconds);
    if (byEta != 0) return byEta;
    final byDistance = a.distanceM.compareTo(b.distanceM);
    if (byDistance != 0) return byDistance;
    return a.bus.busId.compareTo(b.bus.busId);
  }
}

double _round6(double value) => (value * 1e6).roundToDouble() / 1e6;
