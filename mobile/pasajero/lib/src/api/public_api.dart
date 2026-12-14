import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

import '../location/geo.dart';
import '../storage/local_store.dart';
import 'interceptors.dart';
import 'line_detail_cache.dart';

const int searchCoordinateDecimals = 3;

const int nearbyCoordinateDecimals = 4;

Duration? noAutomaticRetry(int retryCount, Object error) => null;

final wallClockProvider = Provider<DateTime Function()>((ref) => DateTime.now);

final monotonicClockProvider = Provider<Duration Function()>((ref) {
  final stopwatch = Stopwatch()..start();
  return () => stopwatch.elapsed;
});

final serverClockProvider = Provider<ServerClock>(
  (ref) => ServerClock(
    deviceNow: ref.watch(wallClockProvider),
    monotonicNow: ref.watch(monotonicClockProvider),
  ),
);

final lineDetailCacheProvider = Provider<LineDetailCache>(
  (ref) => LineDetailCache(ref.watch(localStoreProvider)),
);

final publicDioProvider = Provider<Dio>((ref) {
  final dio = Dio(
    BaseOptions(
      baseUrl: mibusApiBaseUri.toString(),
      connectTimeout: const Duration(seconds: 10),
      receiveTimeout: const Duration(seconds: 15),
      sendTimeout: const Duration(seconds: 15),
    ),
  );
  dio.interceptors.addAll([
    ServerClockInterceptor(ref.watch(serverClockProvider)),
    LineDetailEtagInterceptor(
      ref.watch(lineDetailCacheProvider),
      retryWith: dio,
    ),
  ]);
  ref.onDispose(dio.close);
  return dio;
});

final miBusApiProvider = Provider<api.MiBusApi>(
  (ref) => api.MiBusApi(ref.watch(publicDioProvider)),
);

abstract interface class PublicRepository {
  Future<api.PublicArrivalsResponse> arrivals(GeoPoint origin);

  Future<List<api.PublicLineSummaryResponse>> searchLines(
    String query, {
    GeoPoint? near,
  });

  Future<api.PublicLineDetailResponse> lineDetail(String lineId);

  Future<api.LineEtaResponse> lineEta(
    String lineId,
    Direction direction,
    GeoPoint origin,
  );

  Future<List<api.PublicLiveBusResponse>> lineBuses(String lineId);

  Future<api.PublicFareQuoteResponse> fareQuote(String lineId, GeoPoint from);
}

final class ApiPublicRepository implements PublicRepository {
  ApiPublicRepository(this._api);

  final api.MiBusApi _api;

  @override
  Future<api.PublicArrivalsResponse> arrivals(GeoPoint origin) {
    final point = roundPoint(origin, nearbyCoordinateDecimals);
    return _guard(
      () => _api.public.getPublicArrivals(lat: point.lat, lng: point.lng),
    );
  }

  @override
  Future<List<api.PublicLineSummaryResponse>> searchLines(
    String query, {
    GeoPoint? near,
  }) {
    final point = near == null
        ? null
        : roundPoint(near, searchCoordinateDecimals);
    return _guard(
      () => _api.public.findPublicLines(
        q: query,
        lat: point?.lat,
        lng: point?.lng,
      ),
    );
  }

  @override
  Future<api.PublicLineDetailResponse> lineDetail(String lineId) =>
      _guard(() => _api.public.getPublicLine(id: lineId));

  @override
  Future<api.LineEtaResponse> lineEta(
    String lineId,
    Direction direction,
    GeoPoint origin,
  ) {
    final point = roundPoint(origin, nearbyCoordinateDecimals);
    return _guard(
      () => _api.public.getPublicLineEta(
        id: lineId,
        dir: api.Direction.fromJson(direction.wireName),
        lat: point.lat,
        lng: point.lng,
      ),
    );
  }

  @override
  Future<List<api.PublicLiveBusResponse>> lineBuses(String lineId) =>
      _guard(() => _api.public.listPublicLineBuses(id: lineId));

  @override
  Future<api.PublicFareQuoteResponse> fareQuote(String lineId, GeoPoint from) {
    final point = roundPoint(from, searchCoordinateDecimals);
    return _guard(
      () => _api.public.quotePublicFare(
        id: lineId,
        fromLat: point.lat,
        fromLng: point.lng,
      ),
    );
  }

  static Future<T> _guard<T>(Future<T> Function() call) async {
    try {
      return await call();
    } on DioException catch (error) {
      throw ApiProblem.fromDioException(error);
    }
  }
}

final publicRepositoryProvider = Provider<PublicRepository>(
  (ref) => ApiPublicRepository(ref.watch(miBusApiProvider)),
);

bool isLiveUnavailable(Object error) =>
    error is ApiProblem && error.status == 503;

bool isNotFound(Object error) => error is ApiProblem && error.status == 404;

bool isOffline(Object error) => error is ApiProblem && error.isNetworkError;
