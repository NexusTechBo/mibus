import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

import '../api/public_api.dart';

final class LineDetailData {
  const LineDetailData({required this.detail, this.offlineSince});

  final api.PublicLineDetailResponse detail;

  final DateTime? offlineSince;

  api.PublicRouteResponse? routeById(String routeId) {
    for (final route in detail.routes) {
      if (route.id == routeId) return route;
    }
    return null;
  }

  api.PublicRouteResponse? routeInDirection(Direction direction) {
    for (final route in detail.routes) {
      if (route.direction.value == direction.wireName) return route;
    }
    return null;
  }

  api.PublicRouteResponse? routeFor(Direction direction, {String? routeId}) =>
      (routeId == null ? null : routeById(routeId)) ??
      routeInDirection(direction);

  String? destinationFor(Direction direction) =>
      routeInDirection(direction)?.toName;
}

final lineDetailProvider = FutureProvider.autoDispose
    .family<LineDetailData, String>((ref, lineId) async {
      final repository = ref.watch(publicRepositoryProvider);
      final cache = ref.watch(lineDetailCacheProvider);
      try {
        return LineDetailData(detail: await repository.lineDetail(lineId));
      } on ApiProblem catch (error) {
        if (!error.isNetworkError) rethrow;
        final cached = await cache.get(lineId);
        if (cached == null) rethrow;
        return LineDetailData(
          detail: api.PublicLineDetailResponse.fromJson(cached.body),
          offlineSince: cached.savedAt,
        );
      }
    }, retry: noAutomaticRetry);
