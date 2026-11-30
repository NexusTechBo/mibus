import 'dart:async';

import 'package:mibus_core/mibus_core.dart';

import 'position_transport.dart';

/// Sends positions with `SendPositions` on the tracking hub (option A).
///
/// Opens the connection lazily on the first send and again on the next
/// send after it drops; the sender's backoff paces the retries. The device
/// token travels as `access_token` in the WebSocket URL.
///
/// If a call gets no answer within [invokeTimeout], the connection is
/// closed so the next send opens a fresh one instead of waiting for the
/// SignalR server timeout on a dead socket.
final class SignalRPositionTransport implements PositionTransport {
  /// Creates a transport over [connection].
  SignalRPositionTransport({
    required this._connection,
    this.invokeTimeout = const Duration(seconds: 10),
  });

  /// Creates a transport to the tracking hub of the backend at [baseUri].
  factory SignalRPositionTransport.forBackend({
    required Uri baseUri,
    required String deviceToken,
  }) => SignalRPositionTransport(
    connection: SignalRRealtimeConnection.trackingHub(
      baseUri,
      accessToken: deviceToken,
    ),
  );

  final RealtimeConnection _connection;

  /// How long to wait for the answer of `SendPositions`.
  final Duration invokeTimeout;

  @override
  String get name => 'SignalR';

  @override
  Future<PositionBatchResult> send(PositionBatch batch) async {
    try {
      if (!_connection.isConnected) await _connection.start();
      final result = await _connection
          .invoke('SendPositions', [batch.toJson()])
          .timeout(invokeTimeout);
      if (result is! Map) {
        throw FormatException('SendPositions: se esperaba un objeto', result);
      }
      return PositionBatchResult.fromJson(result.cast<String, Object?>());
    } on TimeoutException catch (error) {
      await close();
      throw TransportException('Sin respuesta del hub', cause: error);
    } on RealtimeException catch (error) {
      if (error.isHubException) {
        throw TransportException(
          'Lote inválido: ${error.serverError}',
          cause: error.cause,
          rejected: true,
        );
      }
      throw TransportException(error.message, cause: error.cause);
    } on FormatException catch (error) {
      throw TransportException('Respuesta inválida del servidor', cause: error);
    }
  }

  @override
  Future<void> close() async {
    try {
      await _connection.stop();
    } on RealtimeException {
      // Closing is best effort.
    }
  }
}
