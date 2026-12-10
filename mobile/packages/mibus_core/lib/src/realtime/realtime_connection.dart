import 'dart:async';

import 'package:signalr_netcore/errors.dart';
import 'package:signalr_netcore/iretry_policy.dart';
import 'package:signalr_netcore/signalr_client.dart';

import '../config.dart';

const String trackingHubPath = '/hubs/tracking';

const String invalidPayloadMarker = 'invalid-batch:';

const String noActiveShiftMarker = 'no-active-shift:';

final class RealtimeException implements Exception {
  const RealtimeException(this.message, [this.cause, this.serverError]);

  final String? serverError;

  bool get isInvalidPayload =>
      serverError?.contains(invalidPayloadMarker) ?? false;

  bool get isNoActiveShift =>
      serverError?.contains(noActiveShiftMarker) ?? false;

  final String message;

  final Object? cause;

  @override
  String toString() =>
      cause == null ? 'RealtimeException: $message' : '$message ($cause)';
}

abstract interface class RealtimeConnection {
  bool get isConnected;

  Future<void> start();

  Future<void> stop();

  Future<Object?> invoke(String method, [List<Object> args = const []]);

  void on(String method, void Function(List<Object?> args) handler);

  void onClose(void Function(Object? error) callback);
}

final class _NoRetryPolicy implements IRetryPolicy {
  const _NoRetryPolicy();

  @override
  int? nextRetryDelayInMilliseconds(RetryContext retryContext) => null;
}

typedef HubConnectionFactory = HubConnection Function();

typedef AccessTokenProvider = Future<String> Function();

final class SignalRRealtimeConnection implements RealtimeConnection {
  SignalRRealtimeConnection({
    required this._hubUri,
    this._accessToken,
    this._accessTokenProvider,
    this._requestTimeout = const Duration(seconds: 10),
    this.startTimeout = const Duration(seconds: 15),
    this.stopTimeout = const Duration(seconds: 5),
    this.serverTimeout = defaultServerTimeout,
    this.keepAliveInterval = defaultKeepAliveInterval,
    HubConnectionFactory? hubFactory,
  }) : _customHubFactory = hubFactory;

  factory SignalRRealtimeConnection.trackingHub(
    Uri baseUri, {
    String? accessToken,
    AccessTokenProvider? accessTokenProvider,
    Duration serverTimeout = defaultServerTimeout,
    Duration keepAliveInterval = defaultKeepAliveInterval,
  }) => SignalRRealtimeConnection(
    hubUri: resolveApiUri(baseUri, trackingHubPath),
    accessToken: accessToken,
    accessTokenProvider: accessTokenProvider,
    serverTimeout: serverTimeout,
    keepAliveInterval: keepAliveInterval,
  );

  static const Duration defaultServerTimeout = Duration(seconds: 30);

  static const Duration defaultKeepAliveInterval = Duration(seconds: 15);

  final Duration startTimeout;

  final Duration serverTimeout;

  final Duration keepAliveInterval;

  final Duration stopTimeout;

  final String? _accessToken;
  final AccessTokenProvider? _accessTokenProvider;
  final HubConnectionFactory? _customHubFactory;
  final Uri _hubUri;
  final Duration _requestTimeout;
  final Map<String, void Function(List<Object?> args)> _handlers = {};
  final List<void Function(Object? error)> _closeCallbacks = [];

  HubConnection? _hub;

  String? _currentToken;

  int _generation = 0;

  @override
  bool get isConnected => _hub?.state == HubConnectionState.Connected;

  @override
  Future<void> start() async {
    _discardCurrent();
    final generation = ++_generation;
    final provider = _accessTokenProvider;
    if (provider != null) {
      try {
        _currentToken = await provider();
      } on Exception catch (error) {
        throw RealtimeException('No se pudo obtener el token de acceso', error);
      }
      if (generation != _generation) {
        throw const RealtimeException('Conexión descartada mientras conectaba');
      }
    } else {
      _currentToken = _accessToken;
    }
    final hub = (_customHubFactory ?? _buildHub)()
      ..serverTimeoutInMilliseconds = serverTimeout.inMilliseconds
      ..keepAliveIntervalInMilliseconds = keepAliveInterval.inMilliseconds;
    _hub = hub;
    for (final MapEntry(key: method, value: handler) in _handlers.entries) {
      _attachHandler(hub, generation, method, handler);
    }
    hub.onclose(({error}) {
      if (generation != _generation) return;
      _hub = null;
      _notifyClosed(error);
    });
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

  HubConnection _buildHub() {
    final hasToken = _accessToken != null || _accessTokenProvider != null;
    return HubConnectionBuilder()
        .withUrl(
          _hubUri.toString(),
          options: HttpConnectionOptions(
            transport: HttpTransportType.WebSockets,
            skipNegotiation: true,
            requestTimeout: _requestTimeout.inMilliseconds,
            accessTokenFactory: hasToken
                ? () async => _currentToken ?? ''
                : null,
          ),
        )
        .withAutomaticReconnect(reconnectPolicy: const _NoRetryPolicy())
        .build();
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
    } catch (_) {}
  }

  void _notifyClosed(Object? error) {
    for (final callback in List.of(_closeCallbacks)) {
      callback(error);
    }
  }
}
