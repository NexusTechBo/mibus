import 'package:signalr_netcore/errors.dart';
import 'package:signalr_netcore/signalr_client.dart';

import '../config.dart';

/// The path of the tracking hub on the backend.
const String trackingHubPath = '/hubs/tracking';

/// The text the backend puts in a `HubException` when it rejects a
/// payload as structurally invalid, e.g. `invalid-batch: positions vacío`.
const String invalidPayloadMarker = 'invalid-batch:';

/// An error raised by a [RealtimeConnection].
final class RealtimeException implements Exception {
  /// Creates an exception with a [message] and the original [cause].
  ///
  /// Set [serverError] when the hub method ran and threw, as opposed to a
  /// connection problem.
  const RealtimeException(this.message, [this.cause, this.serverError]);

  /// The error message sent by the server when the hub method threw, or
  /// `null` for connection errors.
  final String? serverError;

  /// Whether the hub rejected the payload as invalid, so resending it can
  /// never work.
  ///
  /// Only a message with [invalidPayloadMarker] counts: the backend adds it
  /// to the `HubException` of a structurally invalid batch. Any other hub
  /// error (authorization, unexpected exceptions) is retryable.
  bool get isInvalidPayload =>
      serverError?.contains(invalidPayloadMarker) ?? false;

  /// A short description of what failed.
  final String message;

  /// The underlying error, if any.
  final Object? cause;

  @override
  String toString() =>
      cause == null ? 'RealtimeException: $message' : '$message ($cause)';
}

/// A minimal hub connection, so real-time logic can run against a fake in
/// tests.
///
/// It does not reconnect on its own: the owner decides when to retry.
abstract interface class RealtimeConnection {
  /// Whether the connection is open.
  bool get isConnected;

  /// Opens the connection.
  ///
  /// Throws a [RealtimeException] if it cannot connect.
  Future<void> start();

  /// Closes the connection. Does nothing if it is already closed.
  Future<void> stop();

  /// Calls the hub [method] with [args] and returns its result.
  ///
  /// Throws a [RealtimeException] if the call fails.
  Future<Object?> invoke(String method, [List<Object> args = const []]);

  /// Registers [handler] for the server-to-client [method].
  void on(String method, void Function(List<Object?> args) handler);

  /// Registers [callback] to run when the connection closes.
  ///
  /// The callback gets the error that closed it, or `null` after [stop].
  void onClose(void Function(Object? error) callback);
}

/// A [RealtimeConnection] backed by `signalr_netcore`.
///
/// Uses WebSockets without the negotiate request (one round trip less on
/// slow mobile networks). The access token, if any, goes in the
/// `access_token` query parameter, as the backend expects for the hub.
final class SignalRRealtimeConnection implements RealtimeConnection {
  /// Creates a connection to [hubUri].
  ///
  /// Pass an [accessToken] to authenticate (the driver device token); the
  /// passenger connects anonymously.
  SignalRRealtimeConnection({
    required Uri hubUri,
    String? accessToken,
    Duration requestTimeout = const Duration(seconds: 10),
  }) : _hub = HubConnectionBuilder()
           .withUrl(
             hubUri.toString(),
             options: HttpConnectionOptions(
               transport: HttpTransportType.WebSockets,
               skipNegotiation: true,
               requestTimeout: requestTimeout.inMilliseconds,
               accessTokenFactory: accessToken == null
                   ? null
                   : () async => accessToken,
             ),
           )
           .build();

  /// Creates a connection to the tracking hub of the backend at [baseUri].
  factory SignalRRealtimeConnection.trackingHub(
    Uri baseUri, {
    String? accessToken,
  }) => SignalRRealtimeConnection(
    hubUri: resolveApiUri(baseUri, trackingHubPath),
    accessToken: accessToken,
  );

  final HubConnection _hub;

  @override
  bool get isConnected => _hub.state == HubConnectionState.Connected;

  @override
  Future<void> start() async {
    try {
      await _hub.start();
    } catch (error) {
      throw RealtimeException('No se pudo conectar al hub', error);
    }
  }

  @override
  Future<void> stop() async {
    if (_hub.state == HubConnectionState.Disconnected) return;
    try {
      await _hub.stop();
    } catch (error) {
      throw RealtimeException('No se pudo cerrar la conexión', error);
    }
  }

  @override
  Future<Object?> invoke(String method, [List<Object> args = const []]) async {
    try {
      return await _hub.invoke(method, args: args);
    } on GeneralError catch (error) {
      final message = error.message ?? '';
      // Completion errors from the server start with one of these texts
      // (ASP.NET Core); a closed connection also raises GeneralError, with a
      // different message.
      final fromServer =
          message.startsWith('An unexpected error occurred') ||
          message.startsWith('Failed to invoke');
      throw RealtimeException(
        'Falló $method',
        error,
        fromServer ? message : null,
      );
    } catch (error) {
      throw RealtimeException('Falló $method', error);
    }
  }

  @override
  void on(String method, void Function(List<Object?> args) handler) {
    _hub.on(method, (arguments) => handler(arguments ?? const []));
  }

  @override
  void onClose(void Function(Object? error) callback) {
    _hub.onclose(({error}) => callback(error));
  }
}
