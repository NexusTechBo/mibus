import 'package:mibus_core/mibus_core.dart';

import 'position_transport.dart';

final class SignalRPositionTransport implements PositionTransport {
  SignalRPositionTransport({required this._connection});

  factory SignalRPositionTransport.forBackend({
    required Uri baseUri,
    required AccessTokenProvider accessTokenProvider,
  }) => SignalRPositionTransport(
    connection: SignalRRealtimeConnection.trackingHub(
      baseUri,
      accessTokenProvider: accessTokenProvider,
    ),
  );

  final RealtimeConnection _connection;

  @override
  String get name => 'SignalR';

  @override
  Future<PositionBatchResult> send(PositionBatch batch) async {
    try {
      if (!_connection.isConnected) await _connection.start();
      final result = await _connection.invoke('SendPositions', [
        batch.toJson(),
      ]);
      if (result is! Map) {
        throw FormatException('SendPositions: se esperaba un objeto', result);
      }
      return PositionBatchResult.fromJson(result.cast<String, Object?>());
    } on RealtimeException catch (error) {
      if (error.isNoActiveShift) {
        throw TransportException(
          'Sin turno activo: ${error.serverError}',
          cause: error.cause,
          noActiveShift: true,
        );
      }
      if (error.isInvalidPayload) {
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
  Future<void> reset() => close();

  @override
  Future<void> close() async {
    try {
      await _connection.stop();
    } on RealtimeException catch (_) {}
  }
}
