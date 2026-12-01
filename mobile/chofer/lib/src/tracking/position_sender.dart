import 'dart:async';
import 'dart:developer' as developer;
import 'dart:math';

import 'package:mibus_core/mibus_core.dart';

import 'backoff_policy.dart';
import 'position_queue.dart';
import 'position_transport.dart';

final class PositionSender {
  PositionSender({
    required this._queue,
    required this._transport,
    this._backoff = const BackoffPolicy(),
    this.timeout = const Duration(seconds: 10),
    Random? random,
    DateTime Function()? now,
    this.onAttempt,
    this.onConfirmed,
    this.onFailure,
    this.onRejected,
  }) : _random = random ?? Random(),
       _now = now ?? DateTime.now;

  final PositionQueue _queue;
  final PositionTransport _transport;
  final BackoffPolicy _backoff;
  final Random _random;
  final DateTime Function() _now;

  final Duration timeout;

  final void Function(List<Position> batch, DateTime sentAt)? onAttempt;

  final void Function(
    List<Position> confirmed,
    PositionBatchResult result,
    DateTime sentAt,
  )?
  onConfirmed;

  final void Function(Object error, Duration retryIn)? onFailure;

  final void Function(
    List<Position> discarded,
    TransportException error,
    DateTime sentAt,
  )?
  onRejected;

  bool _inFlight = false;
  bool _closed = false;
  int _consecutiveFailures = 0;
  Timer? _retryTimer;

  bool get isSending => _inFlight;

  bool get isWaitingToRetry => _retryTimer != null;

  int get consecutiveFailures => _consecutiveFailures;

  void trigger() {
    if (_closed || _inFlight || _retryTimer != null) return;
    unawaited(_drain());
  }

  Future<void> close() async {
    _closed = true;
    _retryTimer?.cancel();
    _retryTimer = null;
    await _transport.close();
  }

  Future<void> _drain() async {
    _inFlight = true;
    try {
      while (!_closed && !_queue.isEmpty) {
        final batch = _queue.nextBatch();
        final sentAt = _now();
        onAttempt?.call(batch, sentAt);
        try {
          final result = await _transport
              .send(
                PositionBatch(sessionId: _queue.sessionId, positions: batch),
              )
              .timeout(timeout);
          final confirmed = _queue.acknowledge(result.lastSeq);
          if (confirmed.isEmpty) {
            throw TransportException(
              'El servidor confirmó lastSeq ${result.lastSeq}, '
              'anterior a la primera posición pendiente',
            );
          }
          _consecutiveFailures = 0;
          onConfirmed?.call(confirmed, result, sentAt);
        } catch (error, stack) {
          if (_closed) return;
          if (error is TransportException && error.rejected) {
            _consecutiveFailures = 0;
            final discarded = _queue.acknowledge(batch.last.seq);
            onRejected?.call(discarded, error, sentAt);
            continue;
          }
          developer.log(
            'Falló el envío de ${batch.length} posiciones',
            name: 'mibus.sender',
            error: error,
            stackTrace: stack,
          );
          if (error is TimeoutException) await _resetTransport();
          if (_closed) return;
          _consecutiveFailures++;
          final retryIn = _backoff.delayFor(_consecutiveFailures, _random);
          onFailure?.call(_describe(error), retryIn);
          _retryTimer = Timer(retryIn, () {
            _retryTimer = null;
            trigger();
          });
          return;
        }
      }
    } finally {
      _inFlight = false;
    }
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
