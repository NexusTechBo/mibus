import 'dart:async';
import 'dart:math';

import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import 'backoff_policy.dart';
import 'gps_source.dart';
import 'position_sender.dart';
import 'position_transport.dart';
import 'protocol.dart';
import 'sampling_policy.dart';
import 'sqlite_position_queue.dart';

final class TrackingEngineConfig {
  const TrackingEngineConfig({
    this.gpsInterval = const Duration(seconds: 5),
    this.gpsStallTimeout = const Duration(seconds: 30),
    this.gpsRetryDelay = const Duration(seconds: 10),
    this.weakAccuracyAfter = const Duration(seconds: 60),
    this.finishTimeout = const Duration(seconds: 10),
    this.sendTimeout = const Duration(seconds: 10),
    this.backoff = const BackoffPolicy(),
  });

  final Duration gpsInterval;

  final Duration gpsStallTimeout;

  final Duration gpsRetryDelay;

  final Duration weakAccuracyAfter;

  final Duration finishTimeout;

  final Duration sendTimeout;

  final BackoffPolicy backoff;
}

final class TrackingEngine {
  TrackingEngine({
    required this._gps,
    required PositionTransport transport,
    required this._queue,
    ShiftVerifier? verifyShift,
    SamplingPolicy? sampling,
    this.config = const TrackingEngineConfig(),
    Random? random,
    this._now = DateTime.now,
    this.onStatus,
    this.onStopped,
  }) : _verifyShift = verifyShift,
       _sampling = sampling ?? SamplingPolicy() {
    _status = TrackingStatus(
      state: TrackingState.starting,
      sessionId: _queue.sessionId,
      startedAt: _now().toUtc(),
    );
    _sender = PositionSender(
      queue: _queue,
      transport: transport,
      verifyShift: verifyShift,
      backoff: config.backoff,
      timeout: config.sendTimeout,
      random: random,
      now: _now,
      onConfirmed: _onConfirmed,
      onFailure: _onSendFailure,
      onRejected: _onRejected,
      onNoActiveShift: _onNoActiveShift,
      onShiftClosed: () => unawaited(_closeForShift()),
    );
  }

  final GpsSource _gps;
  final SqlitePositionQueue _queue;
  final ShiftVerifier? _verifyShift;
  final SamplingPolicy _sampling;
  final DateTime Function() _now;
  late final PositionSender _sender;

  final TrackingEngineConfig config;

  final void Function(TrackingStatus status)? onStatus;

  final void Function(StopReason reason)? onStopped;

  late TrackingStatus _status;
  StreamSubscription<GpsFix>? _gpsSubscription;
  Timer? _gpsRetryTimer;
  DateTime? _lastReadingAt;
  DateTime? _gpsStartedAt;
  DateTime? _lastAnyReadingAt;
  DateTime? _runningSince;
  DateTime? _inaccurateSince;
  bool _gpsServiceOff = false;
  TrackingState? _terminalState;
  bool _running = false;
  bool _shutDown = false;
  bool _stopNotified = false;

  TrackingStatus get status => _status;

  bool get isRunning => _running;

  String get sessionId => _queue.sessionId;

  void start() {
    if (_running || _shutDown) return;
    _running = true;
    _runningSince = _now();
    try {
      _queue.purge();
    } on Exception catch (error) {
      _recordError('No se pudo limpiar la cola: $error');
    }
    _listenGps();
    _emit();
    _sender.trigger();
  }

  void sendNow() {
    if (!_running || _terminalState != null) return;
    _sampling.forceNext();
    _sender.trigger();
  }

  Future<void> tick() async {
    if (!_running || _terminalState != null) return;
    final now = _now();
    final since = _lastReadingAt ?? _gpsStartedAt;
    if (_gpsRetryTimer == null &&
        since != null &&
        now.difference(since) > config.gpsStallTimeout) {
      _recordError(
        'GPS sin lecturas en ${config.gpsStallTimeout.inSeconds} s; '
        'reiniciando',
      );
      _restartGps();
    }
    try {
      _gpsServiceOff = !await _gps.isServiceEnabled();
    } on Exception catch (_) {}
    if (!_running || _terminalState != null) return;
    _sender.trigger();
    _emit();
  }

  Future<void> verifyShift() async {
    final verify = _verifyShift;
    if (verify == null || !_running) return;
    final ShiftCheck check;
    try {
      check = await verify().timeout(config.sendTimeout);
    } on Object catch (_) {
      return;
    }
    if (check == ShiftCheck.closed) await _closeForShift();
  }

  Future<bool> finish() async {
    if (!_running) return _isQueueEmpty();
    _terminalState = TrackingState.stopping;
    await _stopGps();
    _emit();
    final flushed = await _sender.flush(within: config.finishTimeout);
    await _shutdownSender();
    _notifyStopped(StopReason.ended);
    return flushed;
  }

  Future<void> markAuthLost() async {
    if (_shutDown) return;
    _terminalState = TrackingState.authLost;
    await _stopGps();
    _emit();
    await _shutdownSender();
    _notifyStopped(StopReason.authLost);
  }

  Future<void> stop() async {
    if (_shutDown) return;
    _terminalState ??= TrackingState.stopping;
    await _stopGps();
    await _shutdownSender();
    _emit();
  }

  Future<void> _closeForShift() async {
    if (_shutDown) return;
    _terminalState = TrackingState.shiftClosed;
    await _stopGps();
    try {
      _queue.clear();
    } on Exception catch (error) {
      _recordError('No se pudo vaciar la cola: $error');
    }
    _emit();
    await _shutdownSender();
    _notifyStopped(StopReason.shiftClosed);
  }

  Future<void> _shutdownSender() async {
    _running = false;
    if (_shutDown) return;
    _shutDown = true;
    await _sender.close();
    _emit();
  }

  void _notifyStopped(StopReason reason) {
    if (_stopNotified) return;
    _stopNotified = true;
    onStopped?.call(reason);
  }

  void _listenGps() {
    _gpsStartedAt = _now();
    _lastReadingAt = null;
    _gpsSubscription = _gps
        .fixes(interval: config.gpsInterval)
        .listen(
          _onFix,
          onError: (Object error) {
            if (error is GpsServiceDisabledException) {
              _gpsServiceOff = true;
              _emit();
            } else {
              _recordError('GPS: $error');
            }
            _scheduleGpsRetry();
          },
          onDone: () {
            if (_running) _scheduleGpsRetry();
          },
        );
  }

  Future<void> _stopGps() async {
    _gpsRetryTimer?.cancel();
    _gpsRetryTimer = null;
    final subscription = _gpsSubscription;
    _gpsSubscription = null;
    await subscription?.cancel();
  }

  void _restartGps() {
    unawaited(_gpsSubscription?.cancel());
    _gpsSubscription = null;
    _status = _status.copyWith(gpsRestarts: _status.gpsRestarts + 1);
    _listenGps();
    _emit();
  }

  void _scheduleGpsRetry() {
    if (!_running || _gpsRetryTimer != null) return;
    unawaited(_gpsSubscription?.cancel());
    _gpsSubscription = null;
    _gpsRetryTimer = Timer(config.gpsRetryDelay, () {
      _gpsRetryTimer = null;
      if (_running && _terminalState == null) _restartGps();
    });
  }

  void _onFix(GpsFix fix) {
    if (!_running || _terminalState != null) return;
    final now = _now();
    _lastReadingAt = now;
    _lastAnyReadingAt = now;
    _gpsServiceOff = false;
    final decision = _sampling.evaluate(fix);
    if (decision == SamplingDecision.discardInaccurate) {
      _inaccurateSince ??= now;
      _status = _status.copyWith(
        discardedInaccurate: _status.discardedInaccurate + 1,
      );
      _emit();
      return;
    }
    _inaccurateSince = null;
    _status = _status.copyWith(
      lastFixAt: fix.timestamp.toUtc(),
      lastAccuracyM: fix.accuracyM,
    );
    if (decision == SamplingDecision.enqueue) _enqueue(fix);
    _emit();
  }

  void _enqueue(GpsFix fix) {
    try {
      final (position: _, :dropped) = _queue.add(
        lat: fix.lat,
        lng: fix.lng,
        accuracyM: fix.accuracyM,
        speedKmh: fix.speedKmh,
        heading: fix.heading,
        recordedAt: fix.timestamp,
      );
      _status = _status.copyWith(
        enqueued: _status.enqueued + 1,
        droppedOverflow: _status.droppedOverflow + dropped,
      );
    } on Exception catch (error) {
      _recordError('No se pudo guardar la posición: $error');
      return;
    }
    _sender.trigger();
  }

  void _onConfirmed(
    QueuedBatch batch,
    int confirmed,
    PositionBatchResult result,
    DateTime sentAt,
  ) {
    _status = _status.copyWith(
      confirmed: _status.confirmed + confirmed,
      lastConfirmedAt: _now().toUtc(),
      neighbors: result.neighbors,
      progress: nextProgress(_status.progress, result.progress),
    );
    _emit();
  }

  void _onSendFailure(Object error, Duration retryIn) {
    _recordError('$error · reintento en ${retryIn.inSeconds} s');
  }

  void _onRejected(QueuedBatch batch, int discarded, TransportException error) {
    _status = _status.copyWith(
      discardedInvalid: _status.discardedInvalid + discarded,
    );
    _recordError('$error · lote descartado ($discarded)');
  }

  void _onNoActiveShift(QueuedBatch batch, int discarded, ShiftCheck check) {
    _status = _status.copyWith(
      discardedNoShift: _status.discardedNoShift + discarded,
    );
    _recordError(switch (check) {
      ShiftCheck.active =>
        'El servidor no vio el turno; sigue activo · lote descartado '
            '($discarded)',
      ShiftCheck.closed => 'El turno está cerrado · lote descartado',
      ShiftCheck.unknown =>
        'Sin turno según el servidor y sin poder verificarlo · lote '
            'descartado ($discarded)',
    });
  }

  void _recordError(String message) {
    _status = _status.copyWith(lastError: message, lastErrorAt: _now().toUtc());
    _emit();
  }

  bool _isQueueEmpty() {
    try {
      return _queue.isEmpty;
    } on Exception {
      return false;
    }
  }

  TrackingState _deriveState() {
    final terminal = _terminalState;
    if (terminal != null) return terminal;
    if (_gpsServiceOff) return TrackingState.gpsOff;
    final now = _now();
    final inaccurateSince = _inaccurateSince;
    if (inaccurateSince != null &&
        now.difference(inaccurateSince) >= config.weakAccuracyAfter) {
      return TrackingState.gpsWeak;
    }
    final readingSince = _lastAnyReadingAt ?? _runningSince;
    if (readingSince != null &&
        now.difference(readingSince) > config.gpsStallTimeout) {
      return TrackingState.gpsWeak;
    }
    if (_sender.consecutiveFailures > 0) return TrackingState.offline;
    if (_status.lastFixAt == null && _status.lastConfirmedAt == null) {
      return TrackingState.starting;
    }
    return TrackingState.sharing;
  }

  void _emit() {
    var pending = _status.pending;
    try {
      pending = _queue.length;
    } on Exception catch (_) {}
    _status = _status.copyWith(state: _deriveState(), pending: pending);
    onStatus?.call(_status);
  }
}

BusProgress? nextProgress(BusProgress? current, BusProgress? incoming) {
  if (incoming == null || current == null) return incoming;
  if (incoming.tripId == current.tripId) {
    return incoming.recordedAt.isBefore(current.recordedAt)
        ? current
        : incoming;
  }
  return incoming.recordedAt.isAfter(current.recordedAt) ? incoming : current;
}
