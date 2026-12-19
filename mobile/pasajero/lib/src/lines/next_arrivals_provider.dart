import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/mibus_core.dart';

import '../api/public_api.dart';
import 'eta_estimator.dart';
import 'line_eta_provider.dart';
import 'live_line_provider.dart';

enum ArrivalsStatus { loading, noOrigin, unavailable, error, ready }

final class ArrivalItem {
  const ArrivalItem({
    required this.busId,
    required this.etaSeconds,
    required this.distanceM,
    this.internalNumber,
    this.plate,
    this.occupancy,
    this.progressM,
    this.stale = false,
    this.sinceUpdate,
    this.passed = false,
  });

  final String busId;

  final int etaSeconds;

  final int distanceM;

  final String? internalNumber;

  final String? plate;

  final Occupancy? occupancy;

  final int? progressM;

  final bool stale;

  final Duration? sinceUpdate;

  final bool passed;

  bool get approximate => stale;

  bool get isHere => distanceM < hereDistanceM;
}

final class NextArrivals {
  const NextArrivals({
    required this.status,
    this.items = const [],
    this.passengerProgressM,
    this.farFromRoute = false,
    this.distanceToRouteM,
  });

  final ArrivalsStatus status;

  final List<ArrivalItem> items;

  final int? passengerProgressM;

  final bool farFromRoute;

  final int? distanceToRouteM;
}

const int maxArrivals = 5;

const int hereDistanceM = 30;

final etaEstimatorProvider = Provider<EtaEstimator>(
  (ref) => const EtaEstimator(),
);

final nextArrivalsProvider = Provider.autoDispose.family<NextArrivals, LineKey>(
  (ref, key) {
    final eta = ref.watch(lineEtaProvider(key));
    final live = ref.watch(liveLineProvider(key));
    final value = eta.value;
    if (value == null) {
      return NextArrivals(
        status: eta.hasError ? ArrivalsStatus.error : ArrivalsStatus.loading,
      );
    }
    return switch (value) {
      EtaWithoutOrigin() => const NextArrivals(status: ArrivalsStatus.noOrigin),
      EtaUnavailable() => const NextArrivals(
        status: ArrivalsStatus.unavailable,
      ),
      EtaReady() => combineArrivals(
        value,
        live,
        estimator: ref.read(etaEstimatorProvider),
        now: ref.read(monotonicClockProvider)(),
      ),
    };
  },
);

NextArrivals combineArrivals(
  EtaReady eta,
  LiveLineView live, {
  required EtaEstimator estimator,
  required Duration now,
}) {
  final response = eta.response;
  final routeId = response.routeId;
  final passengerProgress = response.passengerProgressM;
  final items = <String, ArrivalItem>{};
  if (routeId != null && passengerProgress != null) {
    for (final view in live.buses) {
      final estimate = estimator.estimate(
        view.bus,
        routeId: routeId,
        passengerProgressM: passengerProgress,
        now: now,
      );
      if (estimate == null) continue;
      items[view.bus.busId] = ArrivalItem(
        busId: view.bus.busId,
        etaSeconds: estimate.etaSeconds,
        distanceM: estimate.distanceM,
        internalNumber: view.bus.internalNumber,
        plate: view.bus.plate,
        occupancy: view.bus.occupancy,
        progressM: view.bus.progressM,
        stale: view.stale,
        sinceUpdate: view.sinceUpdate,
        passed: estimate.passed,
      );
    }
  }
  final elapsed = now - eta.receivedAt;
  for (final bus in response.buses) {
    if (items.containsKey(bus.busId)) continue;
    final view = live.busById(bus.busId);
    if (live.hasSnapshot && view == null) continue;
    if (view != null && bus.routeId == routeId) continue;
    final remaining = bus.etaSeconds - elapsed.inSeconds;
    items[bus.busId] = ArrivalItem(
      busId: bus.busId,
      etaSeconds: remaining < 0 ? 0 : remaining,
      distanceM: bus.distanceM,
      internalNumber: view?.bus.internalNumber ?? bus.internalNumber,
      plate: view?.bus.plate ?? bus.plate,
      occupancy: view != null
          ? view.bus.occupancy
          : Occupancy.tryFromJson(bus.occupancy?.toJson()),
      progressM: bus.progressM,
      stale: view?.stale ?? !live.connected,
      sinceUpdate: view?.sinceUpdate,
    );
  }
  final sorted = items.values.toList()
    ..sort((a, b) {
      if (a.passed != b.passed) return a.passed ? -1 : 1;
      if (a.passed) {
        final byPastDistance = b.distanceM.compareTo(a.distanceM);
        return byPastDistance != 0
            ? byPastDistance
            : a.busId.compareTo(b.busId);
      }
      final byEta = a.etaSeconds.compareTo(b.etaSeconds);
      if (byEta != 0) return byEta;
      final byDistance = a.distanceM.compareTo(b.distanceM);
      return byDistance != 0 ? byDistance : a.busId.compareTo(b.busId);
    });
  return NextArrivals(
    status: ArrivalsStatus.ready,
    items: List.unmodifiable(sorted.take(maxArrivals)),
    passengerProgressM: passengerProgress,
    farFromRoute: response.farFromRoute,
    distanceToRouteM: response.distanceToRouteM,
  );
}
