import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart' as api;

import '../api/public_api.dart';
import '../app/activity.dart';
import '../app/routes.dart';
import '../location/geo.dart';
import 'frequency_estimator.dart';

final class LineBusesData {
  const LineBusesData({
    required this.buses,
    required this.receivedAt,
    this.unavailable = false,
  });

  final List<api.PublicLiveBusResponse> buses;

  final DateTime receivedAt;

  final bool unavailable;
}

final lineBusesProvider = AsyncNotifierProvider.autoDispose
    .family<LineBusesController, LineBusesData, String>(
      LineBusesController.new,
      retry: noAutomaticRetry,
    );

final class LineBusesController extends AsyncNotifier<LineBusesData> {
  LineBusesController(this.lineId);

  static const Duration maxAge = Duration(seconds: 60);

  final String lineId;

  @override
  Future<LineBusesData> build() async {
    final now = ref.read(wallClockProvider);
    ref.listen(routeActiveProvider(AppRoutes.fares), (previous, active) {
      if (!active || previous == true) return;
      final last = state.value?.receivedAt;
      if (last != null && now().toUtc().difference(last) >= maxAge) {
        ref.invalidateSelf();
      }
    });
    try {
      final buses = await ref.read(publicRepositoryProvider).lineBuses(lineId);
      return LineBusesData(
        buses: List.unmodifiable(buses),
        receivedAt: now().toUtc(),
      );
    } on Exception catch (error) {
      if (isLiveUnavailable(error)) {
        return LineBusesData(
          buses: const [],
          receivedAt: now().toUtc(),
          unavailable: true,
        );
      }
      final previous = state.value;
      if (previous != null) return previous;
      rethrow;
    }
  }
}

final frequencyEstimatorProvider = Provider<FrequencyEstimator>(
  (ref) => const FrequencyEstimator(),
);

List<FrequencySample> frequencySamples(
  Iterable<api.PublicLiveBusResponse> buses,
) => [
  for (final bus in buses)
    FrequencySample(
      direction: bus.direction.value,
      routeId: bus.routeId,
      progressM: bus.progressM,
      avgSpeedKmh: bus.avgSpeedKmh?.toDouble(),
      speedKmh: bus.speedKmh?.toDouble(),
    ),
];

typedef FareQuoteKey = ({String lineId, GeoPoint origin});

final fareQuoteProvider = FutureProvider.autoDispose
    .family<api.PublicFareQuoteResponse, FareQuoteKey>(
      (ref, key) =>
          ref.read(publicRepositoryProvider).fareQuote(key.lineId, key.origin),
      retry: noAutomaticRetry,
    );
