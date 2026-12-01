import 'dart:async';

import 'package:signalr_netcore/errors.dart';
import 'package:signalr_netcore/iretry_policy.dart';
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

/// A retry policy that never retries.
///
/// `signalr_netcore` turns a missing policy into its default one (0, 2, 10
/// and 30 s), so automatic reconnection is on unless a policy like this is
/// passed. MiBus reconnects itself to call `JoinLine` again afterwards.
final class _NoRetryPolicy implements IRetryPolicy {
  const _NoRetryPolicy();

  @override
  int? nextRetryDelayInMilliseconds(RetryContext retryContext) => null;
}

/// Builds a new `signalr_netcore` hub connection.
typedef HubConnectionFactory = HubConnection Function();

/// A [RealtimeConnection] backed by `signalr_netcore`.
///
/// Uses WebSockets without the negotiate request (one round trip less on
/// slow mobile networks). The access token, if any, goes in the
/// `access_token` query parameter, as the backend expects for the hub.
///
/// Every [start] builds a **new** `HubConnection`: reusing one after
/// `stop()` can leave its `start()` pending forever (seen on Android 17).
/// Handlers registered with [on] and [onClose] are attached to each new
/// connection; a discarded connection can no longer reach them, so a late
/// `onclose` from it does not disturb the current one.
///
/// The library's automatic reconnection is turned off: after a drop the
/// owner reconnects and joins its groups again.
///
/// [start] fails after [startTimeout] and [stop] gives up after
/// [stopTimeout] (discarding the connection), so the owner's retry policy
/// always gets an answer.
final class SignalRRealtimeConnection implements RealtimeConnection {
  /// Creates a connection to [hubUri].
  ///
  /// Pass an [accessToken] to authenticate (the driver device token); the
  /// passenger connects anonymously. Pass [hubFactory] in tests to control
  /// the `HubConnection` built on each [start].
  SignalRRealtimeConnection({
    required Uri hubUri,
    String? accessToken,
    Duration requestTimeout = const Duration(seconds: 10),
    this.startTimeout = const Duration(seconds: 15),
    this.stopTimeout = const Duration(seconds: 5),
    HubConnectionFactory? hubFactory,
  }) : _hubFactory =
           hubFactory ??
           (() => HubConnectionBuilder()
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
               .withAutomaticReconnect(reconnectPolicy: const _NoRetryPolicy())
               .build());

  /// Creates a connection to the tracking hub of the backend at [baseUri].
  factory SignalRRealtimeConnection.trackingHub(
    Uri baseUri, {
    String? accessToken,
  }) => SignalRRealtimeConnection(
    hubUri: resolveApiUri(baseUri, trackingHubPath),
    accessToken: accessToken,
  );

  /// How long [start] may take before failing.
  final Duration startTimeout;

  /// How long [stop] may take before the connection is discarded.
  final Duration stopTimeout;

  final HubConnectionFactory _hubFactory;
  final Map<String, void Function(List<Object?> args)> _handlers = {};
  final List<void Function(Object? error)> _closeCallbacks = [];

  HubConnection? _hub;

  /// Increases every time a connection is built or discarded; callbacks of
  /// older connections compare against it and do nothing.
  int _generation = 0;

  @override
  bool get isConnected => _hub?.state == HubConnectionState.Connected;

  @override
  Future<void> start() async {
    _discardCurrent();
    final generation = ++_generation;
    final hub = _hubFactory();
    _hub = hub;
    for (final MapEntry(key: method, value: handler) in _handlers.entries) {
      _attachHandler(hub, generation, method, handler);
    }
    hub.onclose(({error}) {
      if (generation != _generation) return;
      _hub = null;
      _notifyClosed(error);
    });
    // If the library reconnects on its own anyway (a factory without
    // _NoRetryPolicy), treat it as a close: the owner must reconnect and
    // join its groups again.
    hub.onreconnecting(({error}) {
      if (generation != _generation) return;
      _discardCurrent();
      _notifyClosed(error ?? 'reconectando');
    });
    try {
      await hub.start()!.timeout(startTimeout);
    } on TimeoutException catch (error) {
      if (generation == _generation) _discardCurrent();
      throw RealtimeException(
        'Tiempo de espera agotado al conectar (${startTimeout.inSeconds} s)',
        error,
      );
    } catch (error) {
      if (generation == _generation) _hub = null;
      throw RealtimeException('No se pudo conectar al hub', error);
    }
    if (generation != _generation) {
      // stop() or another start() ran meanwhile; this connection is stale.
      unawaited(_stopQuietly(hub));
      throw const RealtimeException('Conexión descartada mientras conectaba');
    }
  }

  @override
  Future<void> stop() async {
    final hub = _hub;
    if (hub == null) return;
    if (hub.state == HubConnectionState.Disconnected) {
      _discardCurrent();
      return;
    }
    final generation = _generation;
    try {
      // Its onclose (same generation) reports the close with a null error.
      await hub.stop().timeout(stopTimeout);
    } on TimeoutException {
      if (generation == _generation) {
        _discardCurrent();
        _notifyClosed(null);
      }
      return;
    } catch (error) {
      if (generation == _generation) _discardCurrent();
      throw RealtimeException('No se pudo cerrar la conexión', error);
    }
    if (generation == _generation) _discardCurrent();
  }

  @override
  Future<Object?> invoke(String method, [List<Object> args = const []]) async {
    final hub = _hub;
    if (hub == null) {
      throw RealtimeException('Falló $method', 'sin conexión');
    }
    try {
      return await hub.invoke(method, args: args);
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
    _handlers[method] = handler;
    final hub = _hub;
    if (hub != null) _attachHandler(hub, _generation, method, handler);
  }

  @override
  void onClose(void Function(Object? error) callback) {
    _closeCallbacks.add(callback);
  }

  void _attachHandler(
    HubConnection hub,
    int generation,
    String method,
    void Function(List<Object?> args) handler,
  ) {
    hub.on(method, (arguments) {
      if (generation == _generation) handler(arguments ?? const []);
    });
  }

  /// Forgets the current connection, stopping it in the background.
  void _discardCurrent() {
    final hub = _hub;
    _hub = null;
    _generation++;
    if (hub != null && hub.state != HubConnectionState.Disconnected) {
      unawaited(_stopQuietly(hub));
    }
  }

  Future<void> _stopQuietly(HubConnection hub) async {
    try {
      await hub.stop().timeout(stopTimeout);
    } catch (_) {
      // The connection is already discarded; nothing else to do.
    }
  }

  void _notifyClosed(Object? error) {
    for (final callback in List.of(_closeCallbacks)) {
      callback(error);
    }
  }
}
