import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart' as api;

import 'line_detail_provider.dart';
import 'line_eta_provider.dart';
import 'live_line_provider.dart';

final class LineRoute {
  const LineRoute({required this.route, required this.matchedById});

  final api.PublicRouteResponse route;

  final bool matchedById;
}

final detailRouteRefreshesProvider = Provider<Set<String>>((ref) => {});

String? activeRouteId(LineEta? eta, LiveLineView live) {
  if (eta case EtaReady(:final response)) {
    if (response.routeId case final routeId?) return routeId;
  }
  final counts = <String, int>{};
  for (final view in live.buses) {
    if (view.stale) continue;
    if (view.bus.routeId case final routeId?) {
      counts[routeId] = (counts[routeId] ?? 0) + 1;
    }
  }
  String? best;
  for (final MapEntry(:key, :value) in counts.entries) {
    if (best == null || value > counts[best]!) best = key;
  }
  return best;
}

final lineRouteProvider = Provider.autoDispose.family<LineRoute?, LineKey>((
  ref,
  key,
) {
  final data = ref.watch(lineDetailProvider(key.lineId)).value;
  if (data == null) return null;
  final routeId = activeRouteId(
    ref.watch(lineEtaProvider(key)).value,
    ref.watch(liveLineProvider(key)),
  );
  if (routeId != null) {
    if (data.routeById(routeId) case final route?) {
      return LineRoute(route: route, matchedById: true);
    }
    final refreshes = ref.read(detailRouteRefreshesProvider);
    if (refreshes.add('${key.lineId}:$routeId')) {
      unawaited(
        Future.microtask(() {
          if (ref.mounted) ref.invalidate(lineDetailProvider(key.lineId));
        }),
      );
    }
  }
  final fallback = data.routeInDirection(key.direction);
  return fallback == null
      ? null
      : LineRoute(route: fallback, matchedById: false);
});
