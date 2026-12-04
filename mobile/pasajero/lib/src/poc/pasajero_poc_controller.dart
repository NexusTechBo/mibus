import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:mibus_core/mibus_core.dart';

final class FeedLogEntry {
  const FeedLogEntry(this.at, this.message);

  final DateTime at;

  final String message;
}

class PasajeroPocController extends ChangeNotifier {
  PasajeroPocController({
    required this._feed,
    this.lineId = pocLine105Id,
    Direction initialDirection = Direction.outbound,
    this.backgroundGrace = const Duration(seconds: 30),
    this.maxLogEntries = 200,
    DateTime Function()? now,
  }) : _direction = initialDirection,
       _now = now ?? DateTime.now;

  final LiveFeed _feed;
  final DateTime Function() _now;

  final String lineId;

  final Duration backgroundGrace;

  final int maxLogEntries;

  final Map<String, BusMoved> _buses = {};
  final List<FeedLogEntry> _log = [];
  final List<StreamSubscription<Object>> _subscriptions = [];
  Direction _direction;
  Timer? _backgroundTimer;
  bool _started = false;
  bool _disposed = false;

  Direction get direction => _direction;

  LiveFeedStatus get status => _feed.status;

  int get reconnectCount => _feed.reconnectCount;

  List<BusMoved> get buses =>
      _buses.values.toList()..sort((a, b) => a.busId.compareTo(b.busId));

  List<FeedLogEntry> get log => List.unmodifiable(_log);

  Future<void> start() async {
    if (_started) return;
    _started = true;
    _subscriptions
      ..add(_feed.statusChanges.listen(_onStatus))
      ..add(_feed.snapshots.listen(_onSnapshot))
      ..add(_feed.busMoved.listen(_onBusMoved))
      ..add(_feed.busRemoved.listen(_onBusRemoved))
      ..add(_feed.connectionFailures.listen(_onConnectionFailure));
    _addLog('Línea 105 · ${_direction.label}');
    await _feed.joinLine(lineId, _direction);
    await _feed.connect();
  }

  Future<void> selectDirection(Direction direction) async {
    if (direction == _direction) return;
    final previous = _direction;
    _direction = direction;
    _buses.clear();
    _addLog('Cambio de sentido: ${direction.label}');
    try {
      await _feed.leaveLine(lineId, previous);
      await _feed.joinLine(lineId, direction);
    } on Exception catch (error) {
      _addLog('Error al cambiar de sentido: $error');
    }
  }

  Future<void> onForeground() async {
    if (!_started) return;
    final hadTimer = _backgroundTimer != null;
    _backgroundTimer?.cancel();
    _backgroundTimer = null;
    if (_feed.status == LiveFeedStatus.connected) {
      if (hadTimer) _addLog('Primer plano: conexión activa');
      return;
    }
    _addLog('Primer plano: reconexión forzada');
    await _feed.reconnectNow();
  }

  void onBackground() {
    if (!_started || _backgroundTimer != null) return;
    _addLog('Segundo plano: se desconecta en ${backgroundGrace.inSeconds} s');
    _backgroundTimer = Timer(backgroundGrace, () {
      _backgroundTimer = null;
      _addLog('Desconectado por estar en segundo plano');
      unawaited(_feed.disconnect());
    });
  }

  Duration ageOf(BusMoved bus) {
    final age = _now().difference(bus.recordedAt);
    return age.isNegative ? Duration.zero : age;
  }

  void _onStatus(LiveFeedStatus status) {
    final detail = switch (status) {
      LiveFeedStatus.connected when _feed.reconnectCount > 0 =>
        'Reconectado (${_feed.reconnectCount})',
      LiveFeedStatus.connecting ||
      LiveFeedStatus.reconnecting => '${status.label}…',
      _ => status.label,
    };
    _addLog(detail);
  }

  void _onConnectionFailure(ConnectionFailure failure) {
    _addLog(connectionFailureText(failure));
  }

  void _onSnapshot(LineSnapshot snapshot) {
    if (snapshot.lineId != lineId || snapshot.direction != _direction) return;
    snapshot.buses.forEach(_keepNewest);
    _addLog(
      'Foto: ${snapshot.buses.length} bus(es) · ${snapshot.direction.label}',
    );
  }

  void _onBusMoved(BusMoved event) {
    if (event.lineId != lineId || event.direction != _direction) return;
    if (_keepNewest(event)) {
      _addLog('${busLabel(event.busId)}: nueva posición');
    }
  }

  void _onBusRemoved(BusRemoved event) {
    if (event.lineId != lineId || event.direction != _direction) return;
    if (_buses.remove(event.busId) == null) return;
    _addLog('${busLabel(event.busId)}: ${busRemovedReasonText(event.reason)}');
  }

  bool _keepNewest(BusMoved bus) {
    final known = _buses[bus.busId];
    if (known != null && !bus.recordedAt.isAfter(known.recordedAt)) {
      return false;
    }
    _buses[bus.busId] = bus;
    return true;
  }

  void _addLog(String message) {
    if (_disposed) return;
    _log.insert(0, FeedLogEntry(_now().toUtc(), message));
    if (_log.length > maxLogEntries) _log.removeLast();
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _backgroundTimer?.cancel();
    for (final subscription in _subscriptions) {
      unawaited(subscription.cancel());
    }
    unawaited(_feed.dispose());
    super.dispose();
  }
}

String busLabel(String busId) {
  final compact = busId.replaceAll('-', '');
  final tail = compact.length > 4
      ? compact.substring(compact.length - 4)
      : compact;
  return 'Bus $tail';
}

String busRemovedReasonText(BusRemovedReason? reason) => switch (reason) {
  BusRemovedReason.directionChanged => 'cambió de sentido',
  BusRemovedReason.shiftEnded => 'terminó su turno',
  null => 'salió de la línea',
};

String formatAge(Duration age) {
  if (age.inSeconds < 60) return 'hace ${age.inSeconds} s';
  if (age.inMinutes < 60) return 'hace ${age.inMinutes} min';
  return 'hace ${age.inHours} h';
}

String connectionFailureText(ConnectionFailure failure) {
  final error = failure.error;
  final reason = error is RealtimeException ? error.message : '$error';
  final seconds = failure.retryIn.inSeconds;
  final retry = seconds == 0
      ? 'reintento inmediato'
      : 'reintento en $seconds s';
  return 'Intento de conexión falló: $reason · $retry';
}
