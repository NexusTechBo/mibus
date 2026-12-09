import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/backoff_policy.dart';
import 'package:mibus_chofer/src/tracking/position_sender.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_chofer/src/tracking/sqlite_position_queue.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';
import 'package:mibus_core/mibus_core.dart';

import 'fakes.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

const _fastBackoff = BackoffPolicy(
  minDelay: Duration(milliseconds: 20),
  maxDelay: Duration(milliseconds: 80),
  jitter: 0,
);

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

void main() {
  late LocalDb db;
  late SqlitePositionQueue queue;
  late FakeTransport transport;
  late FakeClock clock;
  late PositionSender sender;
  late List<(List<Position>, DateTime)> attempts;
  late List<(List<Position>, PositionBatchResult, DateTime)> confirmations;
  late List<(Object, Duration)> failures;
  late List<(List<Position>, TransportException)> rejections;
  late List<(List<Position>, int, ShiftCheck)> noShiftReports;
  late int shiftClosedCount;

  PositionSender createSender({
    BackoffPolicy backoff = _fastBackoff,
    Duration timeout = const Duration(seconds: 2),
    ShiftVerifier? verifyShift,
  }) => sender = PositionSender(
    queue: queue,
    transport: transport,
    verifyShift: verifyShift,
    backoff: backoff,
    timeout: timeout,
    random: ConstantRandom(),
    now: clock.now,
    onAttempt: (batch, sentAt) => attempts.add((batch.positions, sentAt)),
    onConfirmed: (batch, confirmed, result, sentAt) => confirmations.add((
      [
        for (final position in batch.positions)
          if (position.seq <= result.lastSeq) position,
      ],
      result,
      sentAt,
    )),
    onFailure: (error, retryIn) => failures.add((error, retryIn)),
    onRejected: (batch, discarded, error) =>
        rejections.add((batch.positions, error)),
    onNoActiveShift: (batch, discarded, check) =>
        noShiftReports.add((batch.positions, discarded, check)),
    onShiftClosed: () => shiftClosedCount++,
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

  void failWith(List<Exception> errors) {
    final pending = [...errors];
    transport.handler = (batch) => pending.isEmpty
        ? FakeTransport.confirmAll(batch)
        : Future.error(pending.removeAt(0));
  }

  setUp(() {
    db = LocalDb.inMemory();
    queue = SqlitePositionQueue(
      db,
      driverId: 'driver-1',
      sessionId: _sessionId,
    );
    transport = FakeTransport();
    clock = FakeClock(_t0);
    attempts = [];
    confirmations = [];
    failures = [];
    rejections = [];
    noShiftReports = [];
    shiftClosedCount = 0;
  });

  tearDown(() async {
    await sender.close();
    db.close();
  });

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
      final (discarded, error) = rejections.single;
      expect(discarded.map((p) => p.seq), [1, 2, 3]);
      expect(error, same(rejected));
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
      createSender();
      enqueue(11);
      queue.acknowledge(_sessionId, 9);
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

  group('PositionSender no-active-shift', () {
    const noShift = TransportException(
      'Sin turno activo: no-active-shift: El chofer no tiene un turno activo',
      noActiveShift: true,
    );

    test('stops for good when the shift is closed', () async {
      var verifications = 0;
      createSender(
        verifyShift: () async {
          verifications++;
          return ShiftCheck.closed;
        },
      );
      enqueue(150);
      failWith([noShift]);

      sender.trigger();
      await pumpEventQueue();

      expect(verifications, 1);
      expect(transport.batches, hasLength(1));
      final (discarded, count, check) = noShiftReports.single;
      expect(discarded.map((p) => p.seq).first, 1);
      expect(count, 100);
      expect(check, ShiftCheck.closed);
      expect(shiftClosedCount, 1);
      expect(sender.isHalted, isTrue);
      expect(sender.isWaitingToRetry, isFalse);
      expect(queue.length, 50);

      sender.trigger();
      await pumpEventQueue();
      expect(transport.batches, hasLength(1));
    });

    test(
      'goes on with the next batch when the shift is still active',
      () async {
        createSender(verifyShift: () async => ShiftCheck.active);
        enqueue(150);
        failWith([noShift]);

        sender.trigger();
        await pumpEventQueue();

        expect(transport.batches.map((b) => b.positions.first.seq), [1, 101]);
        expect(noShiftReports.single.$3, ShiftCheck.active);
        expect(noShiftReports.single.$2, 100);
        expect(shiftClosedCount, 0);
        expect(sender.isHalted, isFalse);
        expect(failures, isEmpty);
        expect(sender.consecutiveFailures, 0);
        expect(queue.isEmpty, isTrue);
      },
    );

    test(
      'from the second active answer in a row it waits with backoff',
      () async {
        var verifications = 0;
        createSender(
          verifyShift: () async {
            verifications++;
            return ShiftCheck.active;
          },
        );
        enqueue(250);
        failWith([noShift, noShift]);

        sender.trigger();
        await pumpEventQueue();

        expect(verifications, 2);
        expect(transport.batches, hasLength(2));
        expect(sender.isWaitingToRetry, isTrue);
        expect(sender.consecutiveFailures, 1);
        expect(failures.single.$1, same(PositionSender.shiftNotSeenError));
        expect(failures.single.$2, const Duration(milliseconds: 20));
        expect(queue.length, 50);

        final retried = await transport.nextSend();
        await pumpEventQueue();

        expect(retried.positions.first.seq, 201);
        expect(queue.isEmpty, isTrue);
        expect(sender.consecutiveFailures, 0);
      },
    );

    test('a confirmation resets the run of active answers', () async {
      createSender(verifyShift: () async => ShiftCheck.active);
      enqueue(1);
      failWith([noShift]);
      sender.trigger();
      await pumpEventQueue();
      enqueue(1);
      sender.trigger();
      await pumpEventQueue();
      enqueue(1);
      failWith([noShift]);
      sender.trigger();
      await pumpEventQueue();

      expect(failures, isEmpty);
      expect(sender.isWaitingToRetry, isFalse);
      expect(noShiftReports, hasLength(2));
    });

    test('an active shift also resets the failure count', () async {
      createSender(verifyShift: () async => ShiftCheck.active);
      enqueue(1);
      failWith([const TransportException('Sin conexión'), noShift]);

      sender.trigger();
      await pumpEventQueue();
      expect(sender.consecutiveFailures, 1);
      await transport.nextSend();
      await pumpEventQueue();

      expect(sender.consecutiveFailures, 0);
      expect(noShiftReports.single.$3, ShiftCheck.active);
    });

    test('waits and verifies again with the next batch when the check '
        'cannot be done', () async {
      final answers = [ShiftCheck.unknown, ShiftCheck.active];
      var verifications = 0;
      createSender(
        verifyShift: () async {
          verifications++;
          return answers.removeAt(0);
        },
      );
      enqueue(150);
      failWith([noShift, noShift]);

      sender.trigger();
      await pumpEventQueue();

      expect(verifications, 1);
      expect(noShiftReports.single.$3, ShiftCheck.unknown);
      expect(sender.isWaitingToRetry, isTrue);
      expect(sender.isHalted, isFalse);
      expect(failures.single.$2, const Duration(milliseconds: 20));
      expect(queue.length, 50);

      final retried = await transport.nextSend();
      await pumpEventQueue();

      expect(retried.positions.first.seq, 101);
      expect(verifications, 2);
      expect(noShiftReports.map((r) => r.$3), [
        ShiftCheck.unknown,
        ShiftCheck.active,
      ]);
      expect(shiftClosedCount, 0);
      expect(sender.isWaitingToRetry, isFalse);
    });

    test('treats a verifier that fails as unknown', () async {
      createSender(verifyShift: () => Future.error(StateError('sin red')));
      enqueue(2);
      failWith([noShift]);

      sender.trigger();
      await pumpEventQueue();

      expect(noShiftReports.single.$3, ShiftCheck.unknown);
      expect(sender.isHalted, isFalse);
      expect(sender.isWaitingToRetry, isTrue);
    });

    test('treats a verifier that never answers as unknown', () async {
      createSender(
        timeout: const Duration(milliseconds: 30),
        verifyShift: () => Completer<ShiftCheck>().future,
      );
      enqueue(2);
      failWith([noShift]);

      sender.trigger();
      await Future<void>.delayed(const Duration(milliseconds: 60));

      expect(noShiftReports.single.$3, ShiftCheck.unknown);
      expect(sender.isHalted, isFalse);
    });

    test('without a verifier keeps going as unknown', () async {
      createSender();
      enqueue(2);
      failWith([noShift]);

      sender.trigger();
      await pumpEventQueue();

      expect(noShiftReports.single.$3, ShiftCheck.unknown);
      expect(shiftClosedCount, 0);
      expect(sender.isWaitingToRetry, isTrue);
    });

    test('does not report anything when closed while verifying', () async {
      final verification = Completer<ShiftCheck>();
      createSender(verifyShift: () => verification.future);
      enqueue(2);
      failWith([noShift]);

      sender.trigger();
      await pumpEventQueue();
      await sender.close();
      verification.complete(ShiftCheck.closed);
      await pumpEventQueue();

      expect(noShiftReports, isEmpty);
      expect(shiftClosedCount, 0);
    });
  });

  group('PositionSender shiftClosed in the confirmation', () {
    test('acknowledges the batch and stops when the shift is closed', () async {
      var verifications = 0;
      createSender(
        verifyShift: () async {
          verifications++;
          return ShiftCheck.closed;
        },
      );
      transport.handler = FakeTransport.confirmAllWithShiftClosed;
      enqueue(150);

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches, hasLength(1));
      expect(confirmations.single.$2.shiftClosed, isTrue);
      expect(confirmations.single.$1, hasLength(100));
      expect(queue.length, 50);
      expect(verifications, 1);
      expect(shiftClosedCount, 1);
      expect(sender.isHalted, isTrue);
      expect(noShiftReports, isEmpty);

      sender.trigger();
      await pumpEventQueue();
      expect(transport.batches, hasLength(1));
    });

    test('goes on when the shift turns out active', () async {
      var verifications = 0;
      createSender(
        verifyShift: () async {
          verifications++;
          return ShiftCheck.active;
        },
      );
      transport.handler = FakeTransport.confirmAllWithShiftClosed;
      enqueue(150);

      sender.trigger();
      await pumpEventQueue();

      expect(transport.batches, hasLength(2));
      expect(queue.isEmpty, isTrue);
      expect(verifications, 1);
      expect(shiftClosedCount, 0);
      expect(sender.isHalted, isFalse);
      expect(sender.consecutiveFailures, 0);
    });

    test('with an unknown answer keeps sending and verifies at most once '
        'every 30 s', () async {
      var verifications = 0;
      createSender(
        verifyShift: () async {
          verifications++;
          return ShiftCheck.unknown;
        },
      );
      transport.handler = FakeTransport.confirmAllWithShiftClosed;

      enqueue(250);
      sender.trigger();
      await pumpEventQueue();
      expect(transport.batches, hasLength(3));
      expect(queue.isEmpty, isTrue);
      expect(verifications, 1);

      clock.advance(const Duration(seconds: 29));
      enqueue(1);
      sender.trigger();
      await pumpEventQueue();
      expect(transport.batches, hasLength(4));
      expect(verifications, 1);

      clock.advance(const Duration(seconds: 1));
      enqueue(1);
      sender.trigger();
      await pumpEventQueue();
      expect(transport.batches, hasLength(5));
      expect(verifications, 2);
      expect(shiftClosedCount, 0);
      expect(sender.isHalted, isFalse);
    });

    test('a confirmation without shiftClosed does not verify', () async {
      var verifications = 0;
      createSender(
        verifyShift: () async {
          verifications++;
          return ShiftCheck.closed;
        },
      );
      enqueue(3);

      sender.trigger();
      await pumpEventQueue();

      expect(queue.isEmpty, isTrue);
      expect(verifications, 0);
      expect(sender.isHalted, isFalse);
    });

    test('does not stop when closed while verifying', () async {
      final answer = Completer<ShiftCheck>();
      createSender(verifyShift: () => answer.future);
      transport.handler = FakeTransport.confirmAllWithShiftClosed;
      enqueue(3);

      sender.trigger();
      await pumpEventQueue();
      await sender.close();
      answer.complete(ShiftCheck.closed);
      await pumpEventQueue();

      expect(shiftClosedCount, 0);
    });
  });

  group('PositionSender flush', () {
    test('empties the queue within the deadline', () async {
      createSender();
      enqueue(150);

      final flushed = await sender.flush(within: const Duration(seconds: 2));

      expect(flushed, isTrue);
      expect(queue.isEmpty, isTrue);
      expect(transport.batches, hasLength(2));
    });

    test('does not wait for a pending backoff', () async {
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
      expect(sender.isWaitingToRetry, isTrue);

      final flushed = await sender.flush(within: const Duration(seconds: 2));

      expect(flushed, isTrue);
      expect(transport.batches, hasLength(2));
    });

    test('gives up at the deadline and keeps the queue', () async {
      createSender();
      enqueue(3);
      transport.handler = (_) => Completer<PositionBatchResult>().future;

      final watch = Stopwatch()..start();
      final flushed = await sender.flush(
        within: const Duration(milliseconds: 100),
      );

      expect(flushed, isFalse);
      expect(watch.elapsed, lessThan(const Duration(seconds: 1)));
      expect(queue.length, 3);
    });

    test('returns true right away with an empty queue', () async {
      createSender();

      expect(await sender.flush(within: const Duration(seconds: 1)), isTrue);
      expect(transport.batches, isEmpty);
    });
  });
}
