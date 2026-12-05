import 'package:dio/dio.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import 'auth_interceptor.dart';
import 'driver_session.dart';
import 'token_refresher.dart';

Dio createPublicDio(Uri baseUri) => Dio(
  BaseOptions(
    baseUrl: baseUri.toString(),
    connectTimeout: const Duration(seconds: 10),
    receiveTimeout: const Duration(seconds: 15),
    sendTimeout: const Duration(seconds: 15),
  ),
);

Dio createAuthenticatedDio(
  Uri baseUri,
  TokenRefresher refresher, {
  required Dio retryDio,
}) {
  final dio = createPublicDio(baseUri);
  dio.interceptors.add(
    AuthInterceptor(refresher: refresher, retryDio: retryDio),
  );
  return dio;
}

RefreshCall refreshCallFor(
  DriverAuthClient client, {
  DateTime Function() now = DateTime.now,
}) =>
    (refreshToken, deviceId) => guardApi(() async {
      final response = await client.driverRefresh(
        body: DriverRefreshRequest(
          refreshToken: refreshToken,
          deviceId: deviceId,
        ),
      );
      return DriverSession.fromResponse(response, receivedAt: now());
    });

Future<T> guardApi<T>(Future<T> Function() call) async {
  try {
    return await call();
  } on DioException catch (error) {
    if (error.error case final SessionEndedException ended) throw ended;
    throw ApiProblem.fromDioException(error);
  }
}
