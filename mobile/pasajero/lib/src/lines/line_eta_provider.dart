import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart' as api;

import '../api/public_api.dart';
import '../app/activity.dart';
import '../location/geo.dart';
import '../location/location_providers.dart';
import 'live_line_provider.dart';

sealed class LineEta {
  const LineEta();
}

final class EtaWithoutOrigin extends LineEta {
  const EtaWithoutOrigin();
}

final class EtaUnavailable extends LineEta {
  const EtaUnavailable();
}

final class EtaReady extends LineEta {
  const EtaReady({
    required this.response,
    required this.receivedAt,
    required this.origin,
  });

  final api.LineEtaResponse response;

  final Duration receivedAt;

  final GeoPoint origin;
}

final lineEtaProvider = AsyncNotifierProvider.autoDispose
    .family<LineEtaController, LineEta, LineKey>(
      LineEtaController.new,
      retry: noAutomaticRetry,
    );

final class LineEtaController extends AsyncNotifier<LineEta> {
  LineEtaController(this.key);

  static const Duration refreshEvery = Duration(seconds: 60);

  static const double refreshAfterMovingM = 100;

  final LineKey key;

  final Set<String> _knownRoutes = {};

  @override
  Future<LineEta> build() async {
    final origin = ref.read(searchOriginProvider);
    final monotonic = ref.read(monotonicClockProvider);
    final fetchedOrigin = origin?.point;
    Timer? timer;

    void restartTimer() {
      timer?.cancel();
      timer = null;
      final active =
          ref.read(lineOnScreenProvider(key.lineId)) &&
          ref.read(appVisibleProvider);
      if (active) timer = Timer.periodic(refreshEvery, (_) => refresh());
    }

    ref.listen(searchOriginProvider, (_, next) {
      final point = next?.point;
      if (point == null || fetchedOrigin == null) {
        if ((point == null) != (fetchedOrigin == null)) refresh();
        return;
      }
      if (distanceMeters(point, fetchedOrigin) > refreshAfterMovingM) {
        refresh();
      }
    });
    ref.listen(liveLineProvider(key), (previous, next) {
      if (previous != null &&
          next.connectionEpoch != previous.connectionEpoch) {
        refresh();
        return;
      }
      _refreshOnNewRoute(next);
    });
    ref.listen(lineOnScreenProvider(key.lineId), (_, _) => restartTimer());
    ref.listen(appVisibleProvider, (_, _) => restartTimer());
    ref.onDispose(() => timer?.cancel());
    restartTimer();

    if (fetchedOrigin == null) return const EtaWithoutOrigin();
    try {
      final response = await ref
          .read(publicRepositoryProvider)
          .lineEta(key.lineId, key.direction, fetchedOrigin);
      if (!ref.mounted) return const EtaWithoutOrigin();
      _knownRoutes.addAll([
        ?response.routeId,
        for (final bus in response.buses) bus.routeId,
        for (final view in ref.read(liveLineProvider(key)).buses)
          ?view.bus.routeId,
      ]);
      return EtaReady(
        response: response,
        receivedAt: monotonic(),
        origin: fetchedOrigin,
      );
    } on Exception catch (error) {
      if (isLiveUnavailable(error)) return const EtaUnavailable();
      final previous = state.value;
      if (previous != null) return previous;
      rethrow;
    }
  }

  void refresh() {
    if (!ref.mounted) return;
    ref.invalidateSelf();
  }

  void _refreshOnNewRoute(LiveLineView live) {
    final current = state.value;
    if (current is! EtaReady || state.isLoading) return;
    final unknown = {
      for (final view in live.buses)
        if (view.bus.routeId case final routeId?
            when !_knownRoutes.contains(routeId))
          routeId,
    };
    if (unknown.isEmpty) return;
    _knownRoutes.addAll(unknown);
    refresh();
  }
}
