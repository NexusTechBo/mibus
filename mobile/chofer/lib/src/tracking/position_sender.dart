import 'dart:async';
import 'dart:developer' as developer;
import 'dart:math';

import 'package:mibus_core/mibus_core.dart';

import 'backoff_policy.dart';
import 'position_queue.dart';
import 'position_transport.dart';

/// Drains a [PositionQueue] through a [PositionTransport].
///
/// - Only one batch is in flight at a time.
/// - Each send times out after [timeout] (10 s by default). The sender is
///   the only owner of that timeout: when it expires it waits for
///   [PositionTransport.reset] before scheduling the retry.
/// - After a failure it waits according to [BackoffPolicy] (2 to 30 s with
///   jitter) before trying again; new positions do not cut the wait short.
/// - On success it deletes the confirmed positions (`seq <= lastSeq`) and
///   keeps sending while the queue has positions, so a backlog after a
///   signal loss goes out in consecutive batches.
/// - If the server rejects a batch as invalid ([TransportException.rejected]:
///   HTTP 400 or a hub validation error), the batch is discarded from the
///   queue and reported through [onRejected]; resending it would never work.
final class PositionSender {
  /// Creates a sender; nothing is sent until [trigger] is called.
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

  /// How long a send may take before it counts as failed.
  final Duration timeout;

  /// Called right before sending a [batch].
  final void Function(List<Position> batch, DateTime sentAt)? onAttempt;

  /// Called when the server confirms a batch.
  ///
  /// [confirmed] are the positions removed from the queue.
  final void Function(
    List<Position> confirmed,
    PositionBatchResult result,
    DateTime sentAt,
  )?
  onConfirmed;

  /// Called when a send fails; the next attempt runs after [retryIn].
  final void Function(Object error, Duration retryIn)? onFailure;

  /// Called when the server rejects a batch as invalid.
  ///
  /// [discarded] are the positions removed from the queue without
  /// confirmation.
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

  /// Whether a batch is being sent.
  bool get isSending => _inFlight;

  /// Whether the sender is waiting to retry after a failure.
  bool get isWaitingToRetry => _retryTimer != null;

  /// The number of failures since the last successful send.
  int get consecutiveFailures => _consecutiveFailures;

  /// Starts sending if the sender is idle.
  ///
  /// Does nothing while a batch is in flight or while waiting to retry.
  void trigger() {
    if (_closed || _inFlight || _retryTimer != null) return;
    unawaited(_drain());
  }

  /// Stops sending and closes the transport.
  ///
  /// Positions still queued stay in the queue.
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
            // Avoid a tight loop resending a batch the server never confirms.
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
            // Resending an invalid batch never works: drop it and go on.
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
          // Any failure, even an unexpected Error, waits for the backoff:
          // never an immediate retry loop.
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
