import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/backoff_policy.dart';
import 'package:mibus_chofer/src/tracking/position_queue.dart';
import 'package:mibus_chofer/src/tracking/position_sender.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_core/mibus_core.dart';

import 'fakes.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

/// Short delays without jitter, so retries are fast and exact: 20, 40, 80
/// and then 80 ms.
const _fastBackoff = BackoffPolicy(
  minDelay: Duration(milliseconds: 20),
  maxDelay: Duration(milliseconds: 80),
  jitter: 0,
);

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

void main() {
  late PositionQueue queue;
  late FakeTransport transport;
  late FakeClock clock;
  late PositionSender sender;
  late List<(List<Position>, DateTime)> attempts;
  late List<(List<Position>, PositionBatchResult, DateTime)> confirmations;
  late List<(Object, Duration)> failures;
  late List<(List<Position>, TransportException, DateTime)> rejections;

  PositionSender createSender({
    BackoffPolicy backoff = _fastBackoff,
    Duration timeout = const Duration(seconds: 2),
  }) => sender = PositionSender(
    queue: queue,
    transport: transport,
    backoff: backoff,
    timeout: timeout,
    random: ConstantRandom(),
    now: clock.now,
    onAttempt: (batch, sentAt) => attempts.add((batch, sentAt)),
    onConfirmed: (confirmed, result, sentAt) =>
        confirmations.add((confirmed, result, sentAt)),
    onFailure: (error, retryIn) => failures.add((error, retryIn)),
    onRejected: (discarded, error, sentAt) =>
        rejections.add((discarded, error, sentAt)),
  );

  void enqueue(int count) {
    for (var i = 0; i < count; i++) {
      queue.add(
        lat: -17.3935,
        lng: -66.1570,
        accuracyM: 8,
        recordedAt: _t0.add(Duration(seconds: 5 * i)),
      );
    }
  }

  /// Fails the next sends with [errors], in order, then confirms.
  void failWith(List<Exception> errors) {
    final pending = [...errors];
    transport.handler = (batch) => pending.isEmpty
        ? FakeTransport.confirmAll(batch)
        : Future.error(pending.removeAt(0));
  }

  setUp(() {
    queue = PositionQueue(sessionId: _sessionId);
    transport = FakeTransport();
    clock = FakeClock(_t0);
    attempts = [];
    confirmations = [];
    failures = [];
    rejections = [];
  });

  tearDown(() => sender.close());

  group('PositionSender success', () {
    test('does nothing until triggered', () async {
      createSender();
      enqueue(3);

      await pumpEventQueue();

      expect(transport.batches, isEmpty);
    });

    test('does nothing when triggered with an empty queue', () async {
      createSender();

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches, isEmpty);
      expect(sender.isSending, isFalse);
    });

    test('sends the queue with the session id and empties it', () async {
      createSender();
      enqueue(3);

      sender.trigger();
      await pumpEventQueue();

      final batch = transport.batches.single;
      expect(batch.sessionId, _sessionId);
      expect(batch.positions.map((p) => p.seq), [1, 2, 3]);
      expect(queue.isEmpty, isTrue);
      expect(sender.isSending, isFalse);
      expect(sender.consecutiveFailures, 0);
    });

    test('reports the attempt and the confirmation with sentAt', () async {
      createSender();
      enqueue(2);

      sender.trigger();
      await pumpEventQueue();

      final (attempted, attemptAt) = attempts.single;
      expect(attempted.map((p) => p.seq), [1, 2]);
      expect(attemptAt, _t0);
      final (confirmed, result, sentAt) = confirmations.single;
      expect(confirmed.map((p) => p.seq), [1, 2]);
      expect(result.lastSeq, 2);
      expect(sentAt, _t0);
      expect(failures, isEmpty);
    });

    test('drains a backlog in consecutive batches of 100', () async {
      createSender();
      enqueue(250);

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches.map((b) => b.positions.length), [100, 100, 50]);
      expect(transport.batches.map((b) => b.positions.first.seq), [
        1,
        101,
        201,
      ]);
      expect(queue.isEmpty, isTrue);
      expect(confirmations, hasLength(3));
    });

    test('deletes only seq <= lastSeq and sends the rest next', () async {
      createSender();
      enqueue(5);
      var calls = 0;
      transport.handler = (batch) async {
        calls++;
        return PositionBatchResult(
          accepted: 3,
          duplicates: 0,
          rejected: 0,
          lastSeq: calls == 1 ? 3 : batch.positions.last.seq,
        );
      };

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches.map((b) => b.positions.map((p) => p.seq)), [
        [1, 2, 3, 4, 5],
        [4, 5],
      ]);
      expect(confirmations.map((c) => c.$1.length), [3, 2]);
      expect(queue.isEmpty, isTrue);
    });

    test('also deletes duplicates and rejected positions confirmed by the '
        'server', () async {
      createSender();
      enqueue(12);
      transport.handler = (batch) async => const PositionBatchResult(
        accepted: 9,
        duplicates: 1,
        rejected: 2,
        lastSeq: 12,
      );

      sender.trigger();
      await pumpEventQueue();

      expect(queue.isEmpty, isTrue);
      expect(transport.batches, hasLength(1));
    });

    test('sends positions added while a batch was in flight', () async {
      createSender();
      enqueue(2);
      final gate = Completer<void>();
      transport.handler = (batch) async {
        await gate.future;
        return FakeTransport.confirmAll(batch);
      };

      sender.trigger();
      await pumpEventQueue();
      enqueue(1);
      gate.complete();
      await pumpEventQueue();

      expect(transport.batches.map((b) => b.positions.map((p) => p.seq)), [
        [1, 2],
        [3],
      ]);
      expect(queue.isEmpty, isTrue);
    });
  });

  group('PositionSender one send in flight', () {
    test('ignores triggers while a batch is in flight', () async {
      createSender();
      enqueue(3);
      final gate = Completer<PositionBatchResult>();
      transport.handler = (_) => gate.future;

      sender.trigger();
      await pumpEventQueue();
      sender
        ..trigger()
        ..trigger();
      await pumpEventQueue();

      expect(sender.isSending, isTrue);
      expect(transport.batches, hasLength(1));

      gate.complete(
        const PositionBatchResult(
          accepted: 3,
          duplicates: 0,
          rejected: 0,
          lastSeq: 3,
        ),
      );
      await pumpEventQueue();

      expect(sender.isSending, isFalse);
      expect(transport.batches, hasLength(1));
    });
  });

  group('PositionSender rejected batches', () {
    const rejected = TransportException(
      '400: lote inválido',
      statusCode: 400,
      rejected: true,
    );

    test('discards a batch rejected with 400 without backoff', () async {
      createSender();
      enqueue(3);
      failWith([rejected]);

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches, hasLength(1));
      expect(queue.isEmpty, isTrue);
      expect(failures, isEmpty);
      expect(sender.isWaitingToRetry, isFalse);
      expect(sender.consecutiveFailures, 0);
      final (discarded, error, sentAt) = rejections.single;
      expect(discarded.map((p) => p.seq), [1, 2, 3]);
      expect(error, same(rejected));
      expect(sentAt, _t0);
    });

    test('goes on with the next batch after a rejection', () async {
      createSender();
      enqueue(150);
      failWith([rejected]);

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches.map((b) => b.positions.first.seq), [1, 101]);
      expect(rejections.single.$1, hasLength(100));
      expect(confirmations.single.$1, hasLength(50));
      expect(queue.isEmpty, isTrue);
    });

    test('a rejection resets the failure count', () async {
      createSender();
      enqueue(1);
      failWith([const TransportException('500'), rejected]);

      sender.trigger();
      await pumpEventQueue();
      expect(sender.consecutiveFailures, 1);
      await transport.nextSend();
      await pumpEventQueue();

      expect(sender.consecutiveFailures, 0);
      expect(rejections, hasLength(1));
    });
  });

  group('PositionSender retries', () {
    final retried = <String, Exception>{
      '401': const TransportException('401', statusCode: 401),
      '500': const TransportException('500', statusCode: 500),
      '503': const TransportException('503', statusCode: 503),
      'a network error': const TransportException('Sin conexión'),
      'an unexpected exception': const FormatException('respuesta rara'),
    };

    retried.forEach((name, error) {
      test('keeps the batch and retries with backoff after $name', () async {
        createSender();
        enqueue(3);
        failWith([error]);

        sender.trigger();
        await pumpEventQueue();

        expect(queue.length, 3);
        expect(rejections, isEmpty);
        expect(sender.isWaitingToRetry, isTrue);
        expect(sender.consecutiveFailures, 1);
        expect(failures.single.$1, same(error));
        expect(failures.single.$2, const Duration(milliseconds: 20));

        final resent = await transport.nextSend();
        await pumpEventQueue();

        expect(resent.positions.map((p) => p.seq), [1, 2, 3]);
        expect(queue.isEmpty, isTrue);
        expect(sender.isWaitingToRetry, isFalse);
        expect(sender.consecutiveFailures, 0);
      });
    });

    test('grows the wait after each consecutive failure', () async {
      createSender();
      enqueue(1);
      const error = TransportException('500', statusCode: 500);
      failWith([error, error, error, error]);

      // The first send starts synchronously inside trigger(); each
      // nextSend() waits for one retry.
      sender.trigger();
      for (var i = 0; i < 4; i++) {
        await transport.nextSend();
      }
      await pumpEventQueue();

      expect(failures.map((f) => f.$2.inMilliseconds), [20, 40, 80, 80]);
      expect(transport.batches, hasLength(5));
      expect(queue.isEmpty, isTrue);
      expect(sender.consecutiveFailures, 0);
    });

    test('uses the default 2 s backoff after the first failure', () async {
      createSender(backoff: const BackoffPolicy());
      enqueue(1);
      failWith([const TransportException('Sin conexión')]);

      sender.trigger();
      await pumpEventQueue();

      // ConstantRandom gives 0.5, which means no jitter.
      expect(failures.single.$2, const Duration(seconds: 2));
    });

    test('new positions do not cut the wait short', () async {
      createSender(
        backoff: const BackoffPolicy(
          minDelay: Duration(hours: 1),
          maxDelay: Duration(hours: 1),
          jitter: 0,
        ),
      );
      enqueue(1);
      failWith([const TransportException('Sin conexión')]);

      sender.trigger();
      await pumpEventQueue();
      enqueue(1);
      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches, hasLength(1));
      expect(sender.isWaitingToRetry, isTrue);
    });

    test('times out a send that takes too long and retries it', () async {
      createSender(timeout: const Duration(milliseconds: 30));
      enqueue(2);
      var calls = 0;
      transport.handler = (batch) {
        calls++;
        return calls == 1
            ? Completer<PositionBatchResult>().future
            : FakeTransport.confirmAll(batch);
      };

      // The first send starts synchronously inside trigger(); nextSend()
      // waits for the retry after the timeout.
      sender.trigger();
      final retry = await transport.nextSend();
      await pumpEventQueue();

      final (error, retryIn) = failures.single;
      expect(error, isA<TransportException>());
      expect(
        (error as TransportException).message,
        startsWith('Tiempo de espera agotado'),
      );
      expect(error.cause, isA<TimeoutException>());
      expect(retryIn, const Duration(milliseconds: 20));
      expect(retry.positions.map((p) => p.seq), [1, 2]);
      expect(queue.isEmpty, isTrue);
      // The sender owns the timeout and resets the transport before retrying.
      expect(transport.resetCount, 1);
    });

    test('does not reset the transport on non-timeout failures', () async {
      createSender();
      enqueue(1);
      transport.handler = (_) =>
          Future.error(const TransportException('Sin conexión'));

      sender.trigger();
      await pumpEventQueue();

      expect(failures, hasLength(1));
      expect(transport.resetCount, 0);
    });

    test('backs off on an unexpected Error instead of looping', () async {
      createSender();
      enqueue(1);
      transport.handler = (_) => Future.error(StateError('inesperado'));

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches, hasLength(1));
      final (error, retryIn) = failures.single;
      expect(error, isA<StateError>());
      expect(retryIn, greaterThan(Duration.zero));
      expect(sender.isWaitingToRetry, isTrue);
      expect(queue.length, 1);
    });

    test('describes the default timeout as 10 s', () async {
      sender = PositionSender(queue: queue, transport: transport);

      expect(sender.timeout, const Duration(seconds: 10));
    });

    test('retries with backoff when lastSeq confirms nothing', () async {
      queue = PositionQueue(sessionId: _sessionId, firstSeq: 10);
      createSender();
      enqueue(2);
      var calls = 0;
      transport.handler = (batch) async {
        calls++;
        return calls == 1
            ? const PositionBatchResult(
                accepted: 0,
                duplicates: 0,
                rejected: 0,
                lastSeq: 5,
              )
            : FakeTransport.confirmAll(batch);
      };

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches, hasLength(1));
      expect(failures.single.$1, isA<TransportException>());
      expect(sender.isWaitingToRetry, isTrue);
      expect(queue.length, 2);

      await transport.nextSend();
      await pumpEventQueue();
      expect(queue.isEmpty, isTrue);
    });
  });

  group('PositionSender close', () {
    test('closes the transport and keeps the queue', () async {
      createSender();
      enqueue(2);

      await sender.close();
      sender.trigger();
      await pumpEventQueue();

      expect(transport.closeCount, 1);
      expect(transport.batches, isEmpty);
      expect(queue.length, 2);
    });

    test('cancels a pending retry', () async {
      createSender();
      enqueue(1);
      failWith([const TransportException('Sin conexión')]);
      sender.trigger();
      await pumpEventQueue();
      expect(sender.isWaitingToRetry, isTrue);

      await sender.close();
      await Future<void>.delayed(const Duration(milliseconds: 60));

      expect(sender.isWaitingToRetry, isFalse);
      expect(transport.batches, hasLength(1));
    });

    test('does not schedule a retry when the send in flight fails after '
        'closing', () async {
      createSender();
      enqueue(1);
      final gate = Completer<PositionBatchResult>();
      transport.handler = (_) => gate.future;
      sender.trigger();
      await pumpEventQueue();

      await sender.close();
      gate.completeError(const TransportException('Sin conexión'));
      await pumpEventQueue();

      expect(failures, isEmpty);
      expect(sender.isWaitingToRetry, isFalse);
      expect(sender.isSending, isFalse);
      expect(queue.length, 1);
    });
  });
}
