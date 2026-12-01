import 'dart:async';

import 'package:flutter/foundation.dart';
import 'package:mibus_core/mibus_core.dart';

/// An entry of the event log of the proof of concept screen.
final class FeedLogEntry {
  /// Creates an entry.
  const FeedLogEntry(this.at, this.message);

  /// When it happened, in UTC.
  final DateTime at;

  /// What happened, in Spanish.
  final String message;
}

/// The state and actions of the passenger's proof of concept screen.
///
/// Watches line 105 in the selected direction through a [LiveFeed], keeps
/// the last position of each bus and an event log, and applies the
/// lifecycle rules of `docs/02-arquitectura.md`: back in the foreground it
/// reconnects right away; in the background it disconnects after
/// [backgroundGrace].
class PasajeroPocController extends ChangeNotifier {
  /// Creates the controller; call [start] once the screen is shown.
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

  /// The line being watched.
  final String lineId;

  /// How long the app may stay in the background before disconnecting.
  final Duration backgroundGrace;

  /// The maximum number of log entries kept (newest first).
  final int maxLogEntries;

  final Map<String, BusMoved> _buses = {};
  final List<FeedLogEntry> _log = [];
  final List<StreamSubscription<Object>> _subscriptions = [];
  Direction _direction;
  Timer? _backgroundTimer;
  bool _started = false;
  bool _disposed = false;

  /// The selected direction.
  Direction get direction => _direction;

  /// The connection state of the feed.
  LiveFeedStatus get status => _feed.status;

  /// How many times the feed reconnected.
  int get reconnectCount => _feed.reconnectCount;

  /// The buses of the line and direction, sorted by id.
  List<BusMoved> get buses =>
      _buses.values.toList()..sort((a, b) => a.busId.compareTo(b.busId));

  /// The event log, newest first.
  List<FeedLogEntry> get log => List.unmodifiable(_log);

  /// Connects and joins the line in the selected direction.
  Future<void> start() async {
    if (_started) return;
    _started = true;
    _subscriptions
      ..add(_feed.statusChanges.listen(_onStatus))
      ..add(_feed.snapshots.listen(_onSnapshot))
      ..add(_feed.busMoved.listen(_onBusMoved))
      ..add(_feed.connectionFailures.listen(_onConnectionFailure));
    _addLog('Línea 105 · ${_direction.label}');
    await _feed.joinLine(lineId, _direction);
    await _feed.connect();
  }

  /// Switches to [direction]: leaves the current group and joins the new one.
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

  /// Handles the app coming back to the foreground.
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

  /// Handles the app going to the background.
  void onBackground() {
    if (!_started || _backgroundTimer != null) return;
    _addLog('Segundo plano: se desconecta en ${backgroundGrace.inSeconds} s');
    _backgroundTimer = Timer(backgroundGrace, () {
      _backgroundTimer = null;
      _addLog('Desconectado por estar en segundo plano');
      unawaited(_feed.disconnect());
    });
  }

  /// The time since the GPS of [bus] recorded its last position.
  Duration ageOf(BusMoved bus) {
    final age = _now().difference(bus.recordedAt);
    return age.isNegative ? Duration.zero : age;
  }

  void _onStatus(LiveFeedStatus status) {
    // Failures are logged with their reason by _onConnectionFailure.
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
    // A snapshot can be older than a BusMoved already received (events may
    // arrive out of order), so it is merged with the same rule.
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

  /// Stores [bus] unless a position recorded at the same time or later is
  /// already known; returns whether it was stored.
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

/// A short label for a bus id, e.g. `Bus b001` for
/// `00000000-0000-0000-0000-00000000b001`.
String busLabel(String busId) {
  final compact = busId.replaceAll('-', '');
  final tail = compact.length > 4
      ? compact.substring(compact.length - 4)
      : compact;
  return 'Bus $tail';
}

/// Formats an age as `hace 3 s`, `hace 2 min` or `hace 1 h`.
String formatAge(Duration age) {
  if (age.inSeconds < 60) return 'hace ${age.inSeconds} s';
  if (age.inMinutes < 60) return 'hace ${age.inMinutes} min';
  return 'hace ${age.inHours} h';
}

/// The log text of a failed connection attempt, e.g.
/// `Intento de conexión falló: Tiempo de espera agotado · reintento en 5 s`.
String connectionFailureText(ConnectionFailure failure) {
  final error = failure.error;
  final reason = error is RealtimeException ? error.message : '$error';
  final seconds = failure.retryIn.inSeconds;
  final retry = seconds == 0
      ? 'reintento inmediato'
      : 'reintento en $seconds s';
  return 'Intento de conexión falló: $reason · $retry';
}
