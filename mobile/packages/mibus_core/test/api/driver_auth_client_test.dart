import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/api.dart';

class RecordingAdapter implements HttpClientAdapter {
  RecordingAdapter(this.responseJson);

  final Map<String, Object?> responseJson;
  RequestOptions? lastRequest;
  Map<String, Object?>? lastBody;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    lastRequest = options;
    if (requestStream != null) {
      final bytes = await requestStream.expand((chunk) => chunk).toList();
      lastBody = jsonDecode(utf8.decode(bytes)) as Map<String, Object?>;
    }
    return ResponseBody.fromString(
      jsonEncode(responseJson),
      200,
      headers: {
        Headers.contentTypeHeader: [Headers.jsonContentType],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  const sessionJson = <String, Object?>{
    'accessToken': 'access-123',
    'accessTokenExpiresAt': '2026-12-01T15:15:00Z',
    'refreshToken': 'refresh-456',
    'refreshTokenExpiresAt': '2026-12-31T15:00:00Z',
    'driver': {
      'id': '6f1c2b7e-1d1a-4c55-9a3e-2b0f4f1e9c10',
      'fullName': 'Juan Mamani',
      'tenant': {
        'id': '0b6b1f3a-5d2e-4f7a-8c9d-1e2f3a4b5c6d',
        'name': 'Sindicato Mixto de Transporte',
      },
    },
  };

  late RecordingAdapter adapter;
  late MiBusApi api;

  setUp(() {
    adapter = RecordingAdapter(sessionJson);
    final dio = Dio(BaseOptions(baseUrl: 'http://mibus.test'))
      ..httpClientAdapter = adapter;
    api = MiBusApi(dio);
  });

  group('DriverAuthClient.driverLogin', () {
    test('sends POST /driver/auth/login with ci, pin and deviceId', () async {
      await api.driverAuth.driverLogin(
        body: const DriverLoginRequest(
          ci: '7654321',
          pin: '1234',
          deviceId: 'device-abc',
        ),
      );

      final request = adapter.lastRequest!;
      expect(request.method, 'POST');
      expect(request.uri.toString(), 'http://mibus.test/driver/auth/login');
      expect(request.contentType, startsWith('application/json'));
      expect(adapter.lastBody, {
        'ci': '7654321',
        'pin': '1234',
        'deviceId': 'device-abc',
      });
    });

    test('includes optional fields only when they are set', () async {
      await api.driverAuth.driverLogin(
        body: const DriverLoginRequest(
          ci: '7654321',
          pin: '1234',
          deviceId: 'device-abc',
          deviceModel: 'Moto E13',
          tenantSlug: 'sindicato-mixto',
        ),
      );

      expect(adapter.lastBody, containsPair('deviceModel', 'Moto E13'));
      expect(adapter.lastBody, containsPair('tenantSlug', 'sindicato-mixto'));
    });

    test('deserializes tokens, expirations in UTC and the driver', () async {
      final session = await api.driverAuth.driverLogin(
        body: const DriverLoginRequest(
          ci: '7654321',
          pin: '1234',
          deviceId: 'device-abc',
        ),
      );

      expect(session.accessToken, 'access-123');
      expect(session.refreshToken, 'refresh-456');
      expect(session.accessTokenExpiresAt, DateTime.utc(2026, 12, 1, 15, 15));
      expect(session.accessTokenExpiresAt.isUtc, isTrue);
      expect(session.refreshTokenExpiresAt, DateTime.utc(2026, 12, 31, 15));
      expect(session.driver.id, '6f1c2b7e-1d1a-4c55-9a3e-2b0f4f1e9c10');
      expect(session.driver.fullName, 'Juan Mamani');
      expect(session.driver.tenant.name, 'Sindicato Mixto de Transporte');
    });
  });
}
