import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/position_log.dart';
import 'package:mibus_core/mibus_core.dart';

/// A consumer that holds every chunk until the test releases it, so the
/// [IOSink] stays busy flushing (the situation that makes a plain `IOSink`
/// throw `StateError` on `writeln`).
final class _SlowConsumer implements StreamConsumer<List<int>> {
  final List<int> bytes = [];
  final List<Completer<void>> _gates = [];
  bool closed = false;

  int get pendingChunks => _gates.where((g) => !g.isCompleted).length;

  void releaseAll() {
    for (final gate in _gates) {
      if (!gate.isCompleted) gate.complete();
    }
  }

  @override
  Future<void> addStream(Stream<List<int>> stream) async {
    await for (final chunk in stream) {
      final gate = Completer<void>();
      _gates.add(gate);
      await gate.future;
      bytes.addAll(chunk);
    }
  }

  @override
  Future<void> close() async => closed = true;

  List<String> get lines => const LineSplitter().convert(utf8.decode(bytes));
}

Position _position(int seq) => Position(
  seq: seq,
  lat: -17.3935,
  lng: -66.157,
  accuracyM: 8.5,
  recordedAt: DateTime.utc(2026, 12, 3, 14, 5, seq),
);

void main() {
  group('CsvPositionLog', () {
    late _SlowConsumer consumer;
    late CsvPositionLog log;

    setUp(() {
      consumer = _SlowConsumer();
      log = CsvPositionLog(IOSink(consumer));
    });

    test('keeps rows recorded while a flush is in progress', () async {
      log.record(_position(1), outcome: PositionOutcome.confirmed);
      final firstFlush = log.flush();
      await pumpEventQueue();
      expect(consumer.pendingChunks, 1, reason: 'the flush must be stuck');

      // A plain IOSink would throw StateError here.
      log.record(_position(2), outcome: PositionOutcome.notConfirmed);
      log.record(_position(3), outcome: PositionOutcome.rejected);
      final secondFlush = log.flush();
      final closing = log.close();

      while (consumer.pendingChunks > 0 || !consumer.closed) {
        consumer.releaseAll();
        await pumpEventQueue();
      }
      await Future.wait([firstFlush, secondFlush, closing]);

      expect(consumer.lines, hasLength(4));
      expect(consumer.lines.first, CsvPositionLog.header);
      expect(consumer.lines.skip(1).map((line) => line.split(',')[1]), [
        '1',
        '2',
        '3',
      ]);
      expect(consumer.lines.skip(1).map((line) => line.split(',').last), [
        'true',
        'false',
        'rejected',
      ]);
    });

    test('writes nothing to the sink until flushed', () async {
      log.record(_position(1), outcome: PositionOutcome.confirmed);
      await pumpEventQueue();

      expect(consumer.bytes, isEmpty);
    });

    test('ignores rows and flushes after close', () async {
      final closing = log.close();
      log.record(_position(9), outcome: PositionOutcome.confirmed);
      final lateFlush = log.flush();

      while (!consumer.closed) {
        consumer.releaseAll();
        await pumpEventQueue();
      }
      await Future.wait([closing, lateFlush]);

      expect(log.isClosed, isTrue);
      expect(consumer.lines, [CsvPositionLog.header]);
    });

    test('formats a row with an empty sentAt when not sent', () {
      expect(
        CsvPositionLog.formatRow(
          _position(4),
          outcome: PositionOutcome.notConfirmed,
        ),
        '2026-12-03T14:05:04.000Z,4,-17.3935,-66.157,8.5,,false',
      );
    });
  });
}
