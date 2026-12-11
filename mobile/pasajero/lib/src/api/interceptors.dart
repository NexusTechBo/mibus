import 'package:dio/dio.dart';
import 'package:mibus_core/mibus_core.dart';

import 'line_detail_cache.dart';

final class ServerClockInterceptor extends Interceptor {
  ServerClockInterceptor(this._clock, {DateTime Function()? now})
    : _now = now ?? DateTime.now;

  static const String sentAtKey = 'mibus.sentAt';

  final ServerClock _clock;
  final DateTime Function() _now;

  @override
  void onRequest(RequestOptions options, RequestInterceptorHandler handler) {
    options.extra[sentAtKey] = _now();
    handler.next(options);
  }

  @override
  void onResponse(
    Response<dynamic> response,
    ResponseInterceptorHandler handler,
  ) {
    _record(response);
    handler.next(response);
  }

  @override
  void onError(DioException err, ErrorInterceptorHandler handler) {
    final response = err.response;
    if (response != null) _record(response);
    handler.next(err);
  }

  void _record(Response<dynamic> response) {
    final sentAt = response.requestOptions.extra[sentAtKey];
    if (sentAt is! DateTime) return;
    _clock.recordDateHeader(
      response.headers.value('date'),
      sentAt: sentAt,
      receivedAt: _now(),
    );
  }
}

final class LineDetailEtagInterceptor extends Interceptor {
  LineDetailEtagInterceptor(this._cache, {Dio? retryWith}) : _dio = retryWith;

  static const String lineIdKey = 'mibus.lineDetailId';

  static const String unconditionalKey = 'mibus.unconditional';

  static final RegExp _linePath = RegExp(r'^/public/lines/([^/?]+)$');

  final LineDetailCache _cache;

  final Dio? _dio;

  static String? lineIdOf(RequestOptions options) {
    if (options.method.toUpperCase() != 'GET') return null;
    return _linePath.firstMatch(options.uri.path)?.group(1) ??
        _linePath.firstMatch(options.path)?.group(1);
  }

  @override
  Future<void> onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    final lineId = lineIdOf(options);
    if (lineId != null) {
      options.extra[lineIdKey] = lineId;
      if (options.extra[unconditionalKey] != true) {
        final cached = await _cache.get(lineId);
        final etag = cached?.etag;
        if (etag != null) options.headers['If-None-Match'] = etag;
      }
    }
    handler.next(options);
  }

  @override
  Future<void> onResponse(
    Response<dynamic> response,
    ResponseInterceptorHandler handler,
  ) async {
    final lineId = response.requestOptions.extra[lineIdKey];
    if (lineId is! String) return handler.next(response);
    if (response.statusCode == 304) {
      final cached = await _cache.get(lineId);
      if (cached != null) return handler.next(_fromCache(response, cached));
      final retried = await _unconditional(response.requestOptions);
      return handler.next(retried ?? response);
    }
    final data = response.data;
    if (response.statusCode == 200 && data is Map<String, Object?>) {
      await _cache.put(
        lineId,
        etag: response.headers.value('etag'),
        body: data,
      );
    }
    handler.next(response);
  }

  @override
  Future<void> onError(
    DioException err,
    ErrorInterceptorHandler handler,
  ) async {
    final response = err.response;
    final lineId = err.requestOptions.extra[lineIdKey];
    if (response != null && response.statusCode == 304 && lineId is String) {
      final cached = await _cache.get(lineId);
      if (cached != null) return handler.resolve(_fromCache(response, cached));
      try {
        final retried = await _unconditional(err.requestOptions);
        if (retried != null) return handler.resolve(retried);
      } on DioException catch (error) {
        return handler.next(error);
      }
    }
    handler.next(err);
  }

  Future<Response<dynamic>?> _unconditional(RequestOptions options) async {
    final dio = _dio;
    if (dio == null || options.extra[unconditionalKey] == true) return null;
    return dio.fetch<dynamic>(
      options.copyWith(
        headers: {...options.headers}..remove('If-None-Match'),
        extra: {...options.extra, unconditionalKey: true},
      ),
    );
  }

  Response<dynamic> _fromCache(
    Response<dynamic> response,
    CachedLineDetail cached,
  ) => Response<dynamic>(
    requestOptions: response.requestOptions,
    data: cached.body,
    statusCode: 200,
    statusMessage: 'OK',
    headers: response.headers,
    extra: {...response.extra, 'mibus.fromCache': true},
  );
}
