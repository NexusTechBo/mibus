import 'dart:async';

import 'bus_moved.dart';
import 'direction.dart';
import 'json_fields.dart';
import 'live_feed.dart';
import 'realtime_connection.dart';
import 'reconnect_policy.dart';

/// A [LiveFeed] over the SignalR tracking hub.
///
/// Reconnection is handled here, not by `signalr_netcore`, so it also
/// covers a failed first connection and follows [ReconnectPolicy]. After
/// every reconnection it calls `JoinLine` again for each joined line (the
/// server forgets groups when a connection drops) and emits the returned
/// snapshot.
final class SignalRLiveFeed implements LiveFeed {
  /// Creates a feed over [connection].
  ///
  /// [startTimeout] is a safety net on top of the connection's own timeout:
  /// if a connection attempt does not finish in time, it counts as failed
  /// and the retry policy goes on.
  SignalRLiveFeed({
    required this._connection,
    this._policy = const ReconnectPolicy(),
    this.startTimeout = const Duration(seconds: 20),
  }) {
    _connection.on('BusMoved', _onBusMoved);
    _connection.onClose(_onClosed);
  }

  /// Creates a feed connected anonymously to the backend at [baseUri].
  factory SignalRLiveFeed.forBackend(Uri baseUri) => SignalRLiveFeed(
    connection: SignalRRealtimeConnection.trackingHub(baseUri),
  );

  final RealtimeConnection _connection;
  final ReconnectPolicy _policy;

  /// How long a connection attempt may take before it counts as failed.
  final Duration startTimeout;

  final _connectionFailures = StreamController<ConnectionFailure>.broadcast();

  final _busMoved = StreamController<BusMoved>.broadcast();
  final _snapshots = StreamController<LineSnapshot>.broadcast();
  final _statusChanges = StreamController<LiveFeedStatus>.broadcast();

  final Set<(String, Direction)> _lines = {};

  LiveFeedStatus _status = LiveFeedStatus.disconnected;
  Object? _lastError;
  int _reconnectCount = 0;
  int _attempt = 0;
  bool _wanted = false;
  bool _starting = false;
  bool _everConnected = false;
  bool _disposed = false;
  Timer? _retryTimer;

  @override
  Stream<BusMoved> get busMoved => _busMoved.stream;

  @override
  Stream<LineSnapshot> get snapshots => _snapshots.stream;

  @override
  Stream<LiveFeedStatus> get statusChanges => _statusChanges.stream;

  @override
  Stream<ConnectionFailure> get connectionFailures =>
      _connectionFailures.stream;

  @override
  LiveFeedStatus get status => _status;

  @override
  int get reconnectCount => _reconnectCount;

  @override
  Object? get lastError => _lastError;

  @override
  Future<void> connect() async {
    _checkNotDisposed();
    _wanted = true;
    if (_status == LiveFeedStatus.connected || _starting) return;
    _cancelRetry();
    _attempt = 0;
    await _tryStart();
  }

  @override
  Future<void> reconnectNow() async {
    _checkNotDisposed();
    _wanted = true;
    if (_status == LiveFeedStatus.connected || _starting) return;
    _cancelRetry();
    _attempt = 0;
    await _tryStart();
  }

  @override
  Future<void> disconnect() async {
    _wanted = false;
    _cancelRetry();
    try {
      await _connection.stop();
    } on RealtimeException catch (error) {
      _lastError = error;
    }
    _setStatus(LiveFeedStatus.disconnected);
  }

  @override
  Future<void> joinLine(String lineId, Direction direction) async {
    _checkNotDisposed();
    _lines.add((lineId, direction));
    if (_status == LiveFeedStatus.connected) {
      await _join(lineId, direction);
    }
  }

  @override
  Future<void> leaveLine(String lineId, Direction direction) async {
    _checkNotDisposed();
    final removed = _lines.remove((lineId, direction));
    if (!removed || _status != LiveFeedStatus.connected) return;
    try {
      await _connection.invoke('LeaveLine', [lineId, direction.wireName]);
    } on RealtimeException catch (error) {
      // Not fatal: the server drops the group when the connection closes,
      // and events of lines no longer joined are filtered out.
      _lastError = error;
    }
  }

  @override
  Future<void> dispose() async {
    if (_disposed) return;
    await disconnect();
    _disposed = true;
    await Future.wait([
      _busMoved.close(),
      _snapshots.close(),
      _statusChanges.close(),
      _connectionFailures.close(),
    ]);
  }

  Future<void> _tryStart() async {
    _retryTimer = null;
    if (!_wanted || _disposed || _starting) return;
    _starting = true;
    _setStatus(
      _everConnected ? LiveFeedStatus.reconnecting : LiveFeedStatus.connecting,
    );
    Object? failure;
    try {
      await _connection.start().timeout(startTimeout);
    } on TimeoutException catch (error) {
      failure = RealtimeException(
        'Tiempo de espera agotado al conectar (${startTimeout.inSeconds} s)',
        error,
      );
      // Drop the stuck attempt so the next one starts clean.
      unawaited(_connection.stop().catchError((Object _) {}));
    } catch (error) {
      failure = error;
    } finally {
      // Never leave _starting set: a stuck flag would block every retry.
      _starting = false;
    }
    if (failure != null) {
      _lastError = failure;
      _scheduleRetry(failure: failure);
      return;
    }
    if (!_wanted || _disposed) {
      // disconnect() was called while connecting.
      await _connection.stop().catchError((Object _) {});
      _setStatus(LiveFeedStatus.disconnected);
      return;
    }
    _attempt = 0;
    if (_everConnected) _reconnectCount++;
    _everConnected = true;
    _setStatus(LiveFeedStatus.connected);
    await _rejoinAll();
  }

  Future<void> _rejoinAll() async {
    for (final (lineId, direction) in _lines.toList()) {
      if (_status != LiveFeedStatus.connected) return;
      try {
        await _join(lineId, direction);
      } on Exception catch (error) {
        // If the connection dropped, _onClosed schedules the retry and the
        // next connection joins again.
        _lastError = error;
      }
    }
  }

  Future<void> _join(String lineId, Direction direction) async {
    final result = await _connection.invoke('JoinLine', [
      lineId,
      direction.wireName,
    ]);
    if (!_lines.contains((lineId, direction))) return;
    if (result is! List) {
      throw FormatException('JoinLine: se esperaba una lista', result);
    }
    final buses = [
      for (final raw in result)
        BusMoved.fromJson(asJsonObject(raw, 'JoinLine[]')),
    ];
    if (_snapshots.isClosed) return;
    _snapshots.add(
      LineSnapshot(lineId: lineId, direction: direction, buses: buses),
    );
  }

  void _onBusMoved(List<Object?> args) {
    if (args.isEmpty || _busMoved.isClosed) return;
    final BusMoved event;
    try {
      event = BusMoved.fromJson(asJsonObject(args.first, 'BusMoved'));
    } on FormatException catch (error) {
      _lastError = error;
      return;
    }
    if (!_lines.contains((event.lineId, event.direction))) return;
    _busMoved.add(event);
  }

  void _onClosed(Object? error) {
    if (error != null) _lastError = error;
    if (_starting || _disposed) return;
    if (!_wanted) {
      _setStatus(LiveFeedStatus.disconnected);
      return;
    }
    // Only an open connection starts a new retry cycle; the close of a
    // failed or abandoned attempt is already handled by _tryStart and must
    // not reset the backoff.
    if (_status != LiveFeedStatus.connected) return;
    _attempt = 0;
    _scheduleRetry(failure: error ?? 'el servidor cerró la conexión');
  }

  void _scheduleRetry({Object? failure}) {
    if (!_wanted || _disposed) return;
    _setStatus(
      _everConnected ? LiveFeedStatus.reconnecting : LiveFeedStatus.connecting,
    );
    final delay = _policy.delayFor(_attempt);
    _attempt++;
    if (failure != null && !_connectionFailures.isClosed) {
      _connectionFailures.add(
        ConnectionFailure(error: failure, retryIn: delay),
      );
    }
    _cancelRetry();
    _retryTimer = Timer(delay, () => unawaited(_tryStart()));
  }

  void _cancelRetry() {
    _retryTimer?.cancel();
    _retryTimer = null;
  }

  void _setStatus(LiveFeedStatus status) {
    if (_status == status) return;
    _status = status;
    if (!_statusChanges.isClosed) _statusChanges.add(status);
  }

  void _checkNotDisposed() {
    if (_disposed) throw StateError('El LiveFeed ya fue liberado');
  }
}
