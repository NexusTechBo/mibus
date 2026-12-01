import 'dart:async';
import 'dart:math';

import 'package:mibus_core/mibus_core.dart';

import 'backoff_policy.dart';
import 'gps_source.dart';
import 'position_log.dart';
import 'position_queue.dart';
import 'position_sender.dart';
import 'position_transport.dart';
import 'tracking_stats.dart';

/// One run of the driver's tracking service, from start to stop.
///
/// Reads the GPS, discards readings with accuracy worse than
/// [maxAccuracyM], queues the rest and sends them in batches. Plain Dart
/// with every dependency injected, so it runs in tests without plugins;
/// the foreground service only wires it up.
///
/// If the GPS stream fails, or goes quiet for [gpsStallTimeout] (checked on
/// each [tick]), the stream is restarted: inside the service isolate the
/// location plugin has no Activity and can fail without retrying on its
/// own.
final class TrackingSession {
  /// Creates a session; call [start] to begin.
  TrackingSession({
    required this._gps,
    required PositionTransport transport,
    required String sessionId,
    PositionLog log = const NullPositionLog(),
    this.gpsInterval = const Duration(seconds: 5),
    this.maxAccuracyM = 50,
    this.gpsStallTimeout = const Duration(seconds: 30),
    this.gpsRetryDelay = const Duration(seconds: 10),
    int queueCapacity = 720,
    int maxBatchSize = 100,
    BackoffPolicy backoff = const BackoffPolicy(),
    Duration sendTimeout = const Duration(seconds: 10),
    Random? random,
    DateTime Function()? now,
    this.onStats,
  }) : _log = log,
       _now = now ?? DateTime.now,
       _queue = PositionQueue(
         sessionId: sessionId,
         capacity: queueCapacity,
         maxBatchSize: maxBatchSize,
       ) {
    final startedAt = _now().toUtc();
    _stats = TrackingStats(
      sessionId: sessionId,
      transport: transport.name,
      startedAt: startedAt,
      csvPath: log.location,
    );
    _sender = PositionSender(
      queue: _queue,
      transport: transport,
      backoff: backoff,
      timeout: sendTimeout,
      random: random,
      now: _now,
      onAttempt: _onAttempt,
      onConfirmed: _onConfirmed,
      onFailure: _onSendFailure,
      onRejected: _onRejected,
    );
  }

  final GpsSource _gps;
  final PositionLog _log;
  final DateTime Function() _now;
  final PositionQueue _queue;
  late final PositionSender _sender;

  /// How often the GPS is asked for a reading.
  final Duration gpsInterval;

  /// Readings with a worse accuracy, in meters, are discarded.
  final double maxAccuracyM;

  /// How long without readings before the GPS stream is restarted.
  final Duration gpsStallTimeout;

  /// How long to wait before restarting the GPS stream after an error.
  final Duration gpsRetryDelay;

  /// Called whenever [stats] changes.
  final void Function(TrackingStats stats)? onStats;

  late TrackingStats _stats;
  StreamSubscription<GpsFix>? _gpsSubscription;
  Timer? _gpsRetryTimer;
  DateTime? _lastReadingAt;
  DateTime? _gpsStartedAt;
  bool _running = false;

  /// The current counters.
  TrackingStats get stats => _stats;

  /// The id of the session.
  String get sessionId => _queue.sessionId;

  /// Whether the session is reading the GPS.
  bool get isRunning => _running;

  /// Starts reading the GPS.
  void start() {
    if (_running) return;
    _running = true;
    _listenGps();
    _emit();
  }

  /// Runs the periodic checks: restarts a stalled GPS stream, retries an
  /// idle sender and flushes the log.
  Future<void> tick() async {
    if (!_running) return;
    final now = _now();
    final since = _lastReadingAt ?? _gpsStartedAt;
    if (_gpsRetryTimer == null &&
        since != null &&
        now.difference(since) > gpsStallTimeout) {
      _recordError(
        'GPS sin lecturas en ${gpsStallTimeout.inSeconds} s; reiniciando',
      );
      _restartGps();
    }
    _sender.trigger();
    await _log.flush();
  }

  /// Stops the GPS and the sender, and closes the log.
  ///
  /// Positions still queued are written to the log as not confirmed.
  Future<void> stop() async {
    if (!_running) return;
    _running = false;
    _gpsRetryTimer?.cancel();
    _gpsRetryTimer = null;
    await _gpsSubscription?.cancel();
    _gpsSubscription = null;
    await _sender.close();
    for (final position in _queue.pending) {
      _log.record(position, outcome: PositionOutcome.notConfirmed);
    }
    await _log.close();
    _emit();
  }

  void _listenGps() {
    _gpsStartedAt = _now();
    _lastReadingAt = null;
    _gpsSubscription = _gps
        .fixes(interval: gpsInterval)
        .listen(
          _onFix,
          onError: (Object error) {
            _recordError('GPS: $error');
            _scheduleGpsRetry();
          },
          onDone: () {
            if (_running) _scheduleGpsRetry();
          },
        );
  }

  void _restartGps() {
    unawaited(_gpsSubscription?.cancel());
    _gpsSubscription = null;
    _stats = _stats.copyWith(gpsRestarts: _stats.gpsRestarts + 1);
    _listenGps();
    _emit();
  }

  void _scheduleGpsRetry() {
    if (!_running || _gpsRetryTimer != null) return;
    unawaited(_gpsSubscription?.cancel());
    _gpsSubscription = null;
    _gpsRetryTimer = Timer(gpsRetryDelay, () {
      _gpsRetryTimer = null;
      if (_running) _restartGps();
    });
  }

  void _onFix(GpsFix fix) {
    if (!_running) return;
    _lastReadingAt = _now();
    if (fix.accuracyM > maxAccuracyM) {
      _stats = _stats.copyWith(
        discardedInaccurate: _stats.discardedInaccurate + 1,
      );
      _emit();
      return;
    }
    final (:position, :dropped) = _queue.add(
      lat: fix.lat,
      lng: fix.lng,
      accuracyM: fix.accuracyM,
      speedKmh: fix.speedKmh,
      heading: fix.heading,
      recordedAt: fix.timestamp,
    );
    if (dropped != null) {
      _log.record(dropped, outcome: PositionOutcome.notConfirmed);
    }
    _stats = _stats.copyWith(
      lastFixAt: position.recordedAt,
      pending: _queue.length,
      droppedOverflow: _queue.droppedCount,
    );
    _emit();
    _sender.trigger();
  }

  void _onAttempt(List<Position> batch, DateTime sentAt) {
    _stats = _stats.copyWith(sent: _stats.sent + batch.length);
    _emit();
  }

  void _onConfirmed(
    List<Position> confirmed,
    PositionBatchResult result,
    DateTime sentAt,
  ) {
    for (final position in confirmed) {
      _log.record(position, sentAt: sentAt, outcome: PositionOutcome.confirmed);
    }
    _stats = _stats.copyWith(
      confirmed: _stats.confirmed + confirmed.length,
      pending: _queue.length,
    );
    _emit();
  }

  void _onSendFailure(Object error, Duration retryIn) {
    _stats = _stats.copyWith(errors: _stats.errors + 1);
    _recordError('$error · reintento en ${retryIn.inSeconds} s');
  }

  void _onRejected(
    List<Position> discarded,
    TransportException error,
    DateTime sentAt,
  ) {
    for (final position in discarded) {
      _log.record(position, sentAt: sentAt, outcome: PositionOutcome.rejected);
    }
    _stats = _stats.copyWith(
      errors: _stats.errors + 1,
      rejected: _stats.rejected + discarded.length,
      pending: _queue.length,
    );
    _recordError('$error · lote descartado (${discarded.length})');
  }

  void _recordError(String message) {
    _stats = _stats.copyWith(lastError: message, lastErrorAt: _now().toUtc());
    _emit();
  }

  void _emit() => onStats?.call(_stats);
}
