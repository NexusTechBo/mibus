import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart' as api;

import '../api/public_api.dart';
import '../app/activity.dart';
import '../app/routes.dart';
import '../location/geo.dart';
import '../location/location_providers.dart';
import '../storage/local_store.dart';

const String lastArrivalsKey = 'last-arrivals';

const double arrivalsMoveThresholdM = 150;

const double cachedArrivalsMaxDistanceM = 2000;

final class ArrivalsData {
  const ArrivalsData({
    required this.response,
    required this.origin,
    required this.receivedAt,
    this.offline = false,
  });

  final api.PublicArrivalsResponse response;

  final GeoPoint origin;

  final DateTime receivedAt;

  final bool offline;

  ArrivalsData asOffline() => ArrivalsData(
    response: response,
    origin: origin,
    receivedAt: receivedAt,
    offline: true,
  );

  Map<String, Object?> toJson() => {
    'lat': origin.lat,
    'lng': origin.lng,
    'receivedAt': receivedAt.toUtc().toIso8601String(),
    'body': response.toJson(),
  };

  static ArrivalsData? tryFromJson(Object? json) {
    if (json is! Map) return null;
    final lat = json['lat'];
    final lng = json['lng'];
    final receivedAt = DateTime.tryParse(json['receivedAt']?.toString() ?? '');
    final body = json['body'];
    if (lat is! num || lng is! num || receivedAt == null || body is! Map) {
      return null;
    }
    try {
      return ArrivalsData(
        response: api.PublicArrivalsResponse.fromJson(_jsonObject(body)),
        origin: (lat: lat.toDouble(), lng: lng.toDouble()),
        receivedAt: receivedAt.toUtc(),
        offline: true,
      );
    } on Object {
      return null;
    }
  }
}

Map<String, Object?> _jsonObject(Map<Object?, Object?> value) => {
  for (final MapEntry(:key, :value) in value.entries)
    key.toString(): switch (value) {
      final Map<Object?, Object?> map => _jsonObject(map),
      final List<Object?> list => [
        for (final item in list)
          item is Map<Object?, Object?> ? _jsonObject(item) : item,
      ],
      _ => value,
    },
};

final lastArrivalsProvider =
    NotifierProvider<LastArrivalsController, ArrivalsData?>(
      LastArrivalsController.new,
    );

final class LastArrivalsController extends Notifier<ArrivalsData?> {
  Future<ArrivalsData?>? _loading;

  @override
  ArrivalsData? build() {
    unawaited(load());
    return null;
  }

  Future<ArrivalsData?> load() => _loading ??= _readStored();

  Future<ArrivalsData?> _readStored() async {
    final store = ref.read(localStoreProvider);
    ArrivalsData? stored;
    try {
      stored = ArrivalsData.tryFromJson(await store.read(lastArrivalsKey));
    } on Exception {
      stored = null;
    }
    if (!ref.mounted) return stored;
    final current = stateOrNull;
    if (current != null) return current;
    if (stored != null) state = stored;
    return stored;
  }

  void remember(ArrivalsData data) {
    state = data;
    unawaited(
      ref.read(localStoreProvider).write(lastArrivalsKey, data.toJson()),
    );
  }

  ArrivalsData? near(GeoPoint origin) {
    final value = stateOrNull;
    if (value == null) return null;
    return distanceMeters(value.origin, origin) <= cachedArrivalsMaxDistanceM
        ? value.asOffline()
        : null;
  }
}

final arrivalsOriginProvider =
    NotifierProvider<ArrivalsOriginController, SearchOrigin?>(
      ArrivalsOriginController.new,
    );

final class ArrivalsOriginController extends Notifier<SearchOrigin?> {
  @override
  SearchOrigin? build() {
    ref.listen(searchOriginProvider, (_, next) {
      final current = stateOrNull;
      if (shouldMoveArrivalsOrigin(current, next)) state = next;
    });
    return ref.read(searchOriginProvider);
  }
}

bool shouldMoveArrivalsOrigin(SearchOrigin? current, SearchOrigin? next) {
  if (current == null || next == null) return current != next;
  if (current.source != next.source) return true;
  if (current.approximate != next.approximate) return true;
  if (next.source == OriginSource.picked) {
    return current.point != next.point || current.label != next.label;
  }
  return distanceMeters(current.point, next.point) > arrivalsMoveThresholdM;
}

final arrivalsProvider = AsyncNotifierProvider.autoDispose
    .family<ArrivalsController, ArrivalsData, GeoPoint>(
      ArrivalsController.new,
      retry: noAutomaticRetry,
    );

final class ArrivalsController extends AsyncNotifier<ArrivalsData> {
  ArrivalsController(this.origin);

  static const Duration refreshEvery = Duration(seconds: 30);

  final GeoPoint origin;

  @override
  Future<ArrivalsData> build() async {
    final repository = ref.read(publicRepositoryProvider);
    final last = ref.read(lastArrivalsProvider.notifier);
    final now = ref.read(wallClockProvider);
    Timer? timer;
    void schedule(bool active) {
      timer?.cancel();
      timer = active ? Timer.periodic(refreshEvery, (_) => refresh()) : null;
      if (!active) return;
      final last = state.value?.receivedAt;
      if (last != null && now().difference(last) >= refreshEvery) refresh();
    }

    ref.listen(routeActiveProvider(AppRoutes.map), (previous, active) {
      if (previous == null) {
        timer?.cancel();
        timer = active ? Timer.periodic(refreshEvery, (_) => refresh()) : null;
        return;
      }
      schedule(active);
    }, fireImmediately: true);
    ref.onDispose(() => timer?.cancel());

    try {
      final response = await repository.arrivals(origin);
      final data = ArrivalsData(
        response: response,
        origin: origin,
        receivedAt: now().toUtc(),
      );
      last.remember(data);
      return data;
    } on Exception catch (error) {
      final previous = state.value;
      if (previous != null) {
        return isOffline(error) ? previous.asOffline() : previous;
      }
      if (!isOffline(error)) rethrow;
      await last.load();
      if (!ref.mounted) rethrow;
      return last.near(origin) ?? (throw error);
    }
  }

  void refresh() {
    if (!ref.mounted) return;
    ref.invalidateSelf();
  }

  Future<void> refreshNow() async {
    refresh();
    try {
      await future;
    } on Exception {
      return;
    }
  }
}

api.PublicArrivalDirectionResponse? bestDirection(
  api.PublicArrivalLineResponse line,
) {
  api.PublicArrivalDirectionResponse? best;
  for (final direction in line.directions) {
    if (best == null) {
      best = direction;
      continue;
    }
    final next = direction.nextBus;
    final bestNext = best.nextBus;
    if (next != null &&
        (bestNext == null || next.etaSeconds < bestNext.etaSeconds)) {
      best = direction;
    } else if (next == null &&
        bestNext == null &&
        direction.distanceToRouteM < best.distanceToRouteM) {
      best = direction;
    }
  }
  return best;
}
