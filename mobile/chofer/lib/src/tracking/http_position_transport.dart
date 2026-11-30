import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:mibus_core/mibus_core.dart';

import 'position_transport.dart';

/// Sends positions with `POST /driver/positions` (option C).
///
/// Authenticates with `Authorization: Bearer <deviceToken>`. Reuses one
/// [http.Client] so the connection to the backend stays open between
/// batches.
final class HttpPositionTransport implements PositionTransport {
  /// Creates a transport for the backend at [baseUri].
  ///
  /// [client] is the first client (pass a mock in tests); [clientFactory]
  /// creates the replacement after every [reset] (by default an
  /// [http.Client]).
  HttpPositionTransport({
    required Uri baseUri,
    required this._deviceToken,
    http.Client? client,
    http.Client Function()? clientFactory,
  }) : _endpoint = resolveApiUri(baseUri, '/driver/positions'),
       _clientFactory = clientFactory ?? http.Client.new {
    _client = client ?? _clientFactory();
  }

  final Uri _endpoint;
  final String _deviceToken;
  final http.Client Function() _clientFactory;
  late http.Client _client;

  @override
  String get name => 'HTTP';

  @override
  Future<PositionBatchResult> send(PositionBatch batch) async {
    final http.Response response;
    try {
      response = await _client.post(
        _endpoint,
        headers: {
          'Authorization': 'Bearer $_deviceToken',
          'Content-Type': 'application/json; charset=utf-8',
          'Accept': 'application/json',
        },
        body: jsonEncode(batch.toJson()),
      );
    } on http.ClientException catch (error) {
      throw TransportException('Sin conexión: ${error.message}', cause: error);
    }

    switch (response.statusCode) {
      case 200:
        try {
          final json = jsonDecode(utf8.decode(response.bodyBytes));
          if (json is! Map) {
            throw FormatException('Se esperaba un objeto JSON', json);
          }
          return PositionBatchResult.fromJson(json.cast<String, Object?>());
        } on FormatException catch (error) {
          throw TransportException(
            'Respuesta inválida del servidor',
            statusCode: 200,
            cause: error,
          );
        }
      case 400:
        throw TransportException(
          '400: lote inválido (${_problemTitle(response) ?? 'sin detalle'})',
          statusCode: 400,
          rejected: true,
        );
      case 401:
        throw const TransportException(
          '401: token del dispositivo no válido',
          statusCode: 401,
        );
      case final status:
        throw TransportException(
          '$status: ${_problemTitle(response) ?? 'error del servidor'}',
          statusCode: status,
        );
    }
  }

  /// Closes the client, which aborts a request still in flight, and opens a
  /// new one for the next send.
  @override
  Future<void> reset() async {
    _client.close();
    _client = _clientFactory();
  }

  @override
  Future<void> close() async => _client.close();

  /// Reads `title` (and `detail`) from an RFC 9457 ProblemDetails body.
  static String? _problemTitle(http.Response response) {
    try {
      final json = jsonDecode(utf8.decode(response.bodyBytes));
      if (json is! Map) return null;
      final title = json['title'];
      final detail = json['detail'];
      if (title is String && detail is String) return '$title ($detail)';
      return title is String ? title : null;
    } on FormatException {
      return null;
    }
  }
}
