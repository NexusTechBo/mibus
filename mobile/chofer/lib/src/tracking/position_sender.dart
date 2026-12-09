import 'dart:async';
import 'dart:developer' as developer;
import 'dart:math';

import 'package:mibus_core/mibus_core.dart';

import 'backoff_policy.dart';
import 'position_transport.dart';
import 'sqlite_position_queue.dart';

enum ShiftCheck { active, closed, unknown }

typedef ShiftVerifier = Future<ShiftCheck> Function();

final class PositionSender {
  PositionSender({
    required this._queue,
    required this._transport,
    this._verifyShift,
    this._backoff = const BackoffPolicy(),
    this.timeout = const Duration(seconds: 10),
    this.closedShiftCheckInterval = const Duration(seconds: 30),
    Random? random,
    DateTime Function()? now,
    this.onAttempt,
    this.onConfirmed,
    this.onFailure,
    this.onRejected,
    this.onNoActiveShift,
    this.onShiftClosed,
  }) : _random = random ?? Random(),
       _now = now ?? DateTime.now;

  final SqlitePositionQueue _queue;
  final PositionTransport _transport;
  final ShiftVerifier? _verifyShift;
  final BackoffPolicy _backoff;
  final Random _random;
  final DateTime Function() _now;

  final Duration timeout;

  final Duration closedShiftCheckInterval;

  static const Duration flushRetryPause = Duration(seconds: 1);

  static const TransportException shiftNotSeenError = TransportException(
    'El servidor todavía no ve tu turno aunque está abierto; lote descartado',
  );

  final void Function(QueuedBatch batch, DateTime sentAt)? onAttempt;

  final void Function(
    QueuedBatch batch,
    int confirmed,
    PositionBatchResult result,
    DateTime sentAt,
  )?
  onConfirmed;

  final void Function(Object error, Duration retryIn)? onFailure;

  final void Function(
    QueuedBatch batch,
    int discarded,
    TransportException error,
  )?
  onRejected;

  final void Function(QueuedBatch batch, int discarded, ShiftCheck check)?
  onNoActiveShift;

  final void Function()? onShiftClosed;

  bool _inFlight = false;
  bool _closed = false;
  bool _halted = false;
  int _consecutiveFailures = 0;
  int _activeWithoutShiftStreak = 0;
  DateTime? _lastClosedShiftCheckAt;
  Timer? _retryTimer;
  Completer<void>? _idle;

  bool get isSending => _inFlight;

  bool get isWaitingToRetry => _retryTimer != null;

  bool get isHalted => _halted;

  int get consecutiveFailures => _consecutiveFailures;

  void trigger() {
    if (_closed || _halted || _inFlight || _retryTimer != null) return;
    unawaited(_drain());
  }

  Future<bool> flush({required Duration within}) async {
    final deadline = Completer<void>();
    final timer = Timer(within, deadline.complete);
    try {
      while (!deadline.isCompleted && !_closed && !_halted && !_queue.isEmpty) {
        if (!_inFlight) {
          _retryTimer?.cancel();
          _retryTimer = null;
          unawaited(_drain());
        }
        if (_inFlight) {
          final idle = _idle ??= Completer<void>();
          await Future.any([idle.future, deadline.future]);
        }
        if (_retryTimer != null && !deadline.isCompleted) {
          await Future.any([
            Future<void>.delayed(flushRetryPause),
            deadline.future,
          ]);
        }
      }
      return _queue.isEmpty;
    } finally {
      timer.cancel();
    }
  }

  Future<void> close() async {
    _closed = true;
    _retryTimer?.cancel();
    _retryTimer = null;
    _completeIdle();
    await _transport.close();
  }

  Future<void> _drain() async {
    _inFlight = true;
    try {
      while (!_closed && !_halted) {
        final batch = _queue.nextBatch();
        if (batch == null) return;
        final sentAt = _now();
        onAttempt?.call(batch, sentAt);
        try {
          final result = await _transport
              .send(
                PositionBatch(
                  sessionId: batch.sessionId,
                  positions: batch.positions,
                ),
              )
              .timeout(timeout);
          final confirmed = _queue.acknowledge(batch.sessionId, result.lastSeq);
          if (confirmed == 0) {
            throw TransportException(
              'El servidor confirmó lastSeq ${result.lastSeq}, '
              'anterior a la primera posición pendiente',
            );
          }
          _consecutiveFailures = 0;
          _activeWithoutShiftStreak = 0;
          onConfirmed?.call(batch, confirmed, result, sentAt);
          if (result.shiftClosed && await _confirmShiftClosed()) return;
        } catch (error, stack) {
          if (_closed) return;
          if (error is TransportException && error.rejected) {
            _consecutiveFailures = 0;
            final discarded = _queue.discard(batch);
            onRejected?.call(batch, discarded, error);
            continue;
          }
          if (error is TransportException && error.noActiveShift) {
            final discarded = _queue.discard(batch);
            final check = await _checkShift();
            if (_closed) return;
            onNoActiveShift?.call(batch, discarded, check);
            if (check == ShiftCheck.closed) {
              _halted = true;
              onShiftClosed?.call();
              return;
            }
            if (check == ShiftCheck.active) {
              _activeWithoutShiftStreak++;
              if (_activeWithoutShiftStreak < 2) {
                _consecutiveFailures = 0;
                continue;
              }
              _scheduleRetry(shiftNotSeenError);
              return;
            }
          } else {
            developer.log(
              'Falló el envío de ${batch.positions.length} posiciones',
              name: 'mibus.sender',
              error: error,
              stackTrace: stack,
            );
            if (error is TimeoutException) await _resetTransport();
            if (_closed) return;
          }
          _scheduleRetry(error);
          return;
        }
      }
    } finally {
      _inFlight = false;
      _completeIdle();
    }
  }

  void _scheduleRetry(Object error) {
    _consecutiveFailures++;
    final retryIn = _backoff.delayFor(_consecutiveFailures, _random);
    onFailure?.call(_describe(error), retryIn);
    _retryTimer = Timer(retryIn, () {
      _retryTimer = null;
      trigger();
    });
  }

  Future<bool> _confirmShiftClosed() async {
    final now = _now();
    final last = _lastClosedShiftCheckAt;
    if (last != null && now.difference(last) < closedShiftCheckInterval) {
      return false;
    }
    _lastClosedShiftCheckAt = now;
    final check = await _checkShift();
    if (_closed) return true;
    if (check != ShiftCheck.closed) return false;
    _halted = true;
    onShiftClosed?.call();
    return true;
  }

  Future<ShiftCheck> _checkShift() async {
    final verify = _verifyShift;
    if (verify == null) return ShiftCheck.unknown;
    try {
      return await verify().timeout(timeout);
    } on Object catch (error, stack) {
      developer.log(
        'No se pudo verificar el turno',
        name: 'mibus.sender',
        error: error,
        stackTrace: stack,
      );
      return ShiftCheck.unknown;
    }
  }

  void _completeIdle() {
    final idle = _idle;
    _idle = null;
    if (idle != null && !idle.isCompleted) idle.complete();
  }

  Future<void> _resetTransport() async {
    try {
      await _transport.reset();
    } catch (error, stack) {
      developer.log(
        'No se pudo reiniciar el transporte',
        name: 'mibus.sender',
        error: error,
        stackTrace: stack,
      );
    }
  }

  Object _describe(Object error) => switch (error) {
    TimeoutException() => TransportException(
      'Tiempo de espera agotado (${timeout.inSeconds} s)',
      cause: error,
    ),
    _ => error,
  };
}
