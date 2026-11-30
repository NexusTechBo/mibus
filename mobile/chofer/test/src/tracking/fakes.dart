import 'dart:async';
import 'dart:math';

import 'package:mibus_chofer/src/tracking/gps_source.dart';
import 'package:mibus_chofer/src/tracking/position_log.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_core/mibus_core.dart';

/// A [Random] that always returns the same values.
final class ConstantRandom implements Random {
  ConstantRandom({this.intValue = 0, this.doubleValue = 0.5});

  final int intValue;
  final double doubleValue;

  @override
  int nextInt(int max) => intValue.clamp(0, max - 1);

  @override
  double nextDouble() => doubleValue;

  @override
  bool nextBool() => intValue.isOdd;
}

/// A [PositionTransport] whose answers the test controls.
///
/// Every call to [send] is recorded in [batches] and answered by
/// [handler]; by default it confirms the whole batch.
final class FakeTransport implements PositionTransport {
  FakeTransport({this.name = 'Fake'});

  @override
  final String name;

  final List<PositionBatch> batches = [];
  int closeCount = 0;
  int resetCount = 0;

  Future<PositionBatchResult> Function(PositionBatch batch) handler =
      confirmAll;

  final StreamController<PositionBatch> _calls = StreamController.broadcast();

  /// Confirms every position of [batch].
  static Future<PositionBatchResult> confirmAll(PositionBatch batch) async =>
      PositionBatchResult(
        accepted: batch.positions.length,
        duplicates: 0,
        rejected: 0,
        lastSeq: batch.positions.last.seq,
      );

  /// Completes with the next batch sent.
  Future<PositionBatch> nextSend({
    Duration timeout = const Duration(seconds: 2),
  }) => _calls.stream.first.timeout(timeout);

  @override
  Future<PositionBatchResult> send(PositionBatch batch) {
    batches.add(batch);
    _calls.add(batch);
    return handler(batch);
  }

  @override
  Future<void> reset() async => resetCount++;

  @override
  Future<void> close() async => closeCount++;
}

/// A [GpsSource] fed by the test.
final class FakeGps implements GpsSource {
  final List<Duration> requestedIntervals = [];
  StreamController<GpsFix>? _controller;

  /// How many times the stream was (re)started.
  int get listenCount => requestedIntervals.length;

  /// Whether someone is listening to the current stream.
  bool get hasListener => _controller?.hasListener ?? false;

  @override
  Stream<GpsFix> fixes({required Duration interval}) {
    requestedIntervals.add(interval);
    final controller = StreamController<GpsFix>();
    _controller = controller;
    return controller.stream;
  }

  void emit(GpsFix fix) => _controller!.add(fix);

  void fail(Object error) => _controller!.addError(error);

  Future<void> end() => _controller!.close();
}

/// A [PositionLog] that keeps the rows in memory.
final class RecordingLog implements PositionLog {
  RecordingLog({this.location = '/datos/poc.csv'});

  @override
  final String? location;

  final List<({Position position, DateTime? sentAt, PositionOutcome outcome})>
  rows = [];
  int flushCount = 0;
  bool closed = false;

  List<int> seqsWith(PositionOutcome outcome) => [
    for (final row in rows)
      if (row.outcome == outcome) row.position.seq,
  ];

  @override
  void record(
    Position position, {
    DateTime? sentAt,
    required PositionOutcome outcome,
  }) => rows.add((position: position, sentAt: sentAt, outcome: outcome));

  @override
  Future<void> flush() async => flushCount++;

  @override
  Future<void> close() async => closed = true;
}

/// A clock the test moves by hand.
final class FakeClock {
  FakeClock(this.current);

  DateTime current;

  DateTime now() => current;

  void advance(Duration duration) => current = current.add(duration);
}
