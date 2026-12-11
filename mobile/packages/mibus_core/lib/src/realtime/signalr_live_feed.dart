import 'dart:async';

import 'bus_moved.dart';
import 'bus_removed.dart';
import 'direction.dart';
import 'json_fields.dart';
import 'line_bus_moved.dart';
import 'live_feed.dart';
import 'realtime_connection.dart';
import 'reconnect_policy.dart';

final class SignalRLiveFeed implements LiveFeed {
  SignalRLiveFeed({
    required this._connection,
    this._policy = const ReconnectPolicy(),
    this.startTimeout = const Duration(seconds: 20),
  }) {
    _connection.on('BusMoved', _onBusMoved);
    _connection.on('LineBusMoved', _onLineBusMoved);
    _connection.on('BusRemoved', _onBusRemoved);
    _connection.onClose(_onClosed);
  }

  factory SignalRLiveFeed.forBackend(
    Uri baseUri, {
    Duration serverTimeout = SignalRRealtimeConnection.defaultServerTimeout,
    Duration keepAliveInterval =
        SignalRRealtimeConnection.defaultKeepAliveInterval,
    ReconnectPolicy policy = const ReconnectPolicy(),
  }) => SignalRLiveFeed(
    connection: SignalRRealtimeConnection.trackingHub(
      baseUri,
      serverTimeout: serverTimeout,
      keepAliveInterval: keepAliveInterval,
    ),
    policy: policy,
  );

  final RealtimeConnection _connection;
  final ReconnectPolicy _policy;

  final Duration startTimeout;

  final _connectionFailures = StreamController<ConnectionFailure>.broadcast();
  final _joinFailures = StreamController<JoinFailure>.broadcast();

  final _busMoved = StreamController<BusMoved>.broadcast();
  final _lineBusMoved = StreamController<LineBusMovedEvent>.broadcast();
  final _busRemoved = StreamController<BusRemoved>.broadcast();
  final _snapshots = StreamController<LineSnapshot>.broadcast();
  final _statusChanges = StreamController<LiveFeedStatus>.broadcast();

  final Set<(String, Direction)> _lines = {};
  final Set<(String, Direction)> _leaving = {};
  final Map<String, (String, Direction)> _busGroups = {};
  final Map<String, (String, Direction)> _routeGroups = {};
  final Map<String, String?> _busRoutes = {};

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
  Stream<LineBusMovedEvent> get lineBusMoved => _lineBusMoved.stream;

  @override
  Stream<BusRemoved> get busRemoved => _busRemoved.stream;

  @override
  Stream<LineSnapshot> get snapshots => _snapshots.stream;

  @override
  Stream<LiveFeedStatus> get statusChanges => _statusChanges.stream;

  @override
  Stream<ConnectionFailure> get connectionFailures =>
      _connectionFailures.stream;

  @override
  Stream<JoinFailure> get joinFailures => _joinFailures.stream;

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
      try {
        await _join(lineId, direction);
      } on Exception catch (error) {
        _lastError = error;
        _reportJoinFailure(lineId, direction, error);
        rethrow;
      }
    }
  }

  @override
  Future<void> leaveLine(String lineId, Direction direction) async {
    _checkNotDisposed();
    final group = (lineId, direction);
    final removed = _lines.remove(group);
    _forgetGroup(group);
    if (!removed || _status != LiveFeedStatus.connected) return;
    _leaving.add(group);
    try {
      await _connection.invoke('LeaveLine', [lineId, direction.wireName]);
    } on RealtimeException catch (error) {
      _lastError = error;
    } finally {
      _leaving.remove(group);
    }
  }

  @override
  Future<void> dispose() async {
    if (_disposed) return;
    await disconnect();
    _disposed = true;
    await Future.wait([
      _busMoved.close(),
      _lineBusMoved.close(),
      _busRemoved.close(),
      _snapshots.close(),
      _statusChanges.close(),
      _connectionFailures.close(),
      _joinFailures.close(),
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
      unawaited(_connection.stop().catchError((Object _) {}));
    } catch (error) {
      failure = error;
    } finally {
      _starting = false;
    }
    if (failure != null) {
      _lastError = failure;
      _scheduleRetry(failure: failure);
      return;
    }
    if (!_wanted || _disposed) {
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
        _lastError = error;
        _reportJoinFailure(lineId, direction, error);
      }
    }
  }

  void _reportJoinFailure(String lineId, Direction direction, Object error) {
    if (_joinFailures.isClosed || !_lines.contains((lineId, direction))) {
      return;
    }
    _joinFailures.add(
      JoinFailure(lineId: lineId, direction: direction, error: error),
    );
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
    for (final bus in buses) {
      _learn(bus.busId, bus.routeId, (lineId, direction));
    }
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
    final group = (event.lineId, event.direction);
    if (!_lines.contains(group)) return;
    _learn(event.busId, event.routeId, group);
    _busMoved.add(event);
  }

  void _onLineBusMoved(List<Object?> args) {
    if (args.isEmpty || _lineBusMoved.isClosed) return;
    final LineBusMoved bus;
    try {
      bus = LineBusMoved.fromJson(asJsonObject(args.first, 'LineBusMoved'));
    } on FormatException catch (error) {
      _lastError = error;
      return;
    }
    final group = _groupOf(bus);
    if (group == null || !_lines.contains(group)) return;
    _learn(bus.busId, bus.routeId, group);
    final (lineId, direction) = group;
    _lineBusMoved.add(
      LineBusMovedEvent(lineId: lineId, direction: direction, bus: bus),
    );
  }

  (String, Direction)? _groupOf(LineBusMoved bus) {
    final routeId = bus.routeId;
    if (routeId != null) {
      if (_routeGroups[routeId] case final byRoute?) return byRoute;
    }
    final byBus = _busGroups[bus.busId];
    if (byBus != null &&
        (routeId == null || routeId == _busRoutes[bus.busId])) {
      return byBus;
    }
    if (_lines.length == 1 && _leaving.isEmpty) return _lines.first;
    return null;
  }

  void _learn(String busId, String? routeId, (String, Direction) group) {
    _busGroups[busId] = group;
    _busRoutes[busId] = routeId;
    if (routeId != null) _routeGroups[routeId] = group;
  }

  void _forgetGroup((String, Direction) group) {
    final buses = [
      for (final MapEntry(:key, :value) in _busGroups.entries)
        if (value == group) key,
    ];
    for (final busId in buses) {
      _busGroups.remove(busId);
      _busRoutes.remove(busId);
    }
    _routeGroups.removeWhere((_, value) => value == group);
  }

  void _onBusRemoved(List<Object?> args) {
    if (args.isEmpty || _busRemoved.isClosed) return;
    final BusRemoved event;
    try {
      event = BusRemoved.fromJson(asJsonObject(args.first, 'BusRemoved'));
    } on FormatException catch (error) {
      _lastError = error;
      return;
    }
    final group = (event.lineId, event.direction);
    if (!_lines.contains(group)) return;
    if (_busGroups[event.busId] == group) {
      _busGroups.remove(event.busId);
      _busRoutes.remove(event.busId);
    }
    _busRemoved.add(event);
  }

  void _onClosed(Object? error) {
    if (error != null) _lastError = error;
    if (_starting || _disposed) return;
    if (!_wanted) {
      _setStatus(LiveFeedStatus.disconnected);
      return;
    }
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
