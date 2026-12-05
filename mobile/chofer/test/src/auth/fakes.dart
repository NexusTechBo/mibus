import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:mibus_chofer/src/auth/driver_session.dart';
import 'package:mibus_chofer/src/auth/session_store.dart';

final class MemorySecureStore implements SecureStore {
  final Map<String, String> values = {};

  Object? readError;

  Object? writeError;

  @override
  Future<String?> read(String key) async {
    if (readError case final error?) throw error;
    return values[key];
  }

  @override
  Future<void> write(String key, String value) async {
    if (writeError case final error?) throw error;
    values[key] = value;
  }

  @override
  Future<void> delete(String key) async => values.remove(key);
}

final DateTime fixedNow = DateTime.utc(2026, 12, 4, 14);

DriverSession sessionWith({
  String accessToken = 'access-1',
  String refreshToken = 'refresh-1',
  Duration accessValidFor = const Duration(minutes: 15),
  DateTime? now,
}) => DriverSession(
  accessToken: accessToken,
  accessTokenExpiresAt: (now ?? fixedNow).add(accessValidFor),
  refreshToken: refreshToken,
  refreshTokenExpiresAt: (now ?? fixedNow).add(const Duration(days: 30)),
  driverId: 'driver-1',
  driverName: 'Carlos Mamani Quispe',
  tenantId: 'tenant-1',
  tenantName: 'Central de prueba',
);

Map<String, Object?> sessionJson({
  required String accessToken,
  required String refreshToken,
  Duration accessValidFor = const Duration(minutes: 15),
  String driverName = 'Carlos Mamani Quispe',
  String tenantName = 'Central de prueba',
}) => {
  'accessToken': accessToken,
  'accessTokenExpiresAt': fixedNow.add(accessValidFor).toIso8601String(),
  'refreshToken': refreshToken,
  'refreshTokenExpiresAt': fixedNow
      .add(const Duration(days: 30))
      .toIso8601String(),
  'driver': {
    'id': 'driver-1',
    'fullName': driverName,
    'tenant': {'id': 'tenant-1', 'name': tenantName},
  },
};

final class RecordedRequest {
  RecordedRequest(this.method, this.path, this.headers, this.body);

  final String method;

  final String path;

  final HttpHeaders headers;

  final Map<String, Object?>? body;

  String? get bearer {
    final value = headers.value(HttpHeaders.authorizationHeader);
    return value != null && value.startsWith('Bearer ')
        ? value.substring(7)
        : null;
  }
}

final class FakeReply {
  const FakeReply(this.status, [this.body, this.headers = const {}]);

  factory FakeReply.problem(
    int status,
    String type, {
    Map<String, Object?> extensions = const {},
    Map<String, String> headers = const {},
  }) => FakeReply(status, {
    'type': type,
    'title': type,
    'status': status,
    ...extensions,
  }, headers);

  final int status;

  final Object? body;

  final Map<String, String> headers;
}

typedef FakeHandler = FutureOr<FakeReply> Function(RecordedRequest request);

final class FakeApiServer {
  FakeApiServer._(this._server)
    : baseUri = Uri.parse('http://127.0.0.1:${_server.port}') {
    _server.listen(_handle);
  }

  static Future<FakeApiServer> start() async =>
      FakeApiServer._(await HttpServer.bind(InternetAddress.loopbackIPv4, 0));

  final HttpServer _server;

  final Map<String, FakeHandler> handlers = {};

  final List<RecordedRequest> requests = [];

  final Uri baseUri;

  List<RecordedRequest> requestsTo(String path) => [
    for (final request in requests)
      if (request.path == path) request,
  ];

  Future<void> close() => _server.close(force: true);

  Future<void> _handle(HttpRequest request) async {
    final text = await utf8.decodeStream(request);
    final body = text.isEmpty ? null : jsonDecode(text) as Map<String, Object?>;
    final recorded = RecordedRequest(
      request.method,
      request.uri.path,
      request.headers,
      body,
    );
    requests.add(recorded);
    final handler = handlers['${request.method} ${request.uri.path}'];
    final reply = handler == null
        ? const FakeReply(404)
        : await handler(recorded);
    final response = request.response..statusCode = reply.status;
    reply.headers.forEach(response.headers.set);
    if (reply.body != null) {
      response.headers.contentType = ContentType(
        'application',
        reply.status >= 400 ? 'problem+json' : 'json',
        charset: 'utf-8',
      );
      response.write(jsonEncode(reply.body));
    }
    await response.close();
  }
}
