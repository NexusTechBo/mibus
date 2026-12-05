import 'package:dio/dio.dart';

import 'token_refresher.dart';

final class AuthInterceptor extends QueuedInterceptor {
  AuthInterceptor({required this._refresher, required this._retryDio});

  static const String retriedKey = 'mibus.authRetried';

  final TokenRefresher _refresher;
  final Dio _retryDio;

  @override
  Future<void> onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    try {
      final token = await _refresher.validAccessToken();
      options.headers['Authorization'] = 'Bearer $token';
      handler.next(options);
    } on Exception catch (error) {
      handler.reject(
        DioException(
          requestOptions: options,
          error: error,
          type: DioExceptionType.unknown,
        ),
      );
    }
  }

  @override
  Future<void> onError(
    DioException err,
    ErrorInterceptorHandler handler,
  ) async {
    final options = err.requestOptions;
    if (err.response?.statusCode != 401 || options.extra[retriedKey] == true) {
      handler.next(err);
      return;
    }
    final sent = _bearerOf(options);
    try {
      final token = await _refresher.accessTokenAfterUnauthorized(sent ?? '');
      final retry = options.copyWith(
        headers: {...options.headers, 'Authorization': 'Bearer $token'},
        extra: {...options.extra, retriedKey: true},
      );
      handler.resolve(await _retryDio.fetch<Object?>(retry));
    } on DioException catch (error) {
      handler.next(error);
    } on Exception catch (error) {
      handler.next(err.copyWith(error: error));
    }
  }

  static String? _bearerOf(RequestOptions options) {
    final header = options.headers['Authorization'];
    if (header is! String || !header.startsWith('Bearer ')) return null;
    return header.substring('Bearer '.length);
  }
}
