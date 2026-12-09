import 'dart:async';
import 'dart:math';

import 'package:mibus_chofer/src/tracking/gps_source.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_chofer/src/tracking/tracking_bridge.dart';
import 'package:mibus_core/mibus_core.dart';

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

  static Future<PositionBatchResult> confirmAll(PositionBatch batch) async =>
      PositionBatchResult(
        accepted: batch.positions.length,
        duplicates: 0,
        rejected: 0,
        lastSeq: batch.positions.last.seq,
      );

  static Future<PositionBatchResult> confirmAllWithShiftClosed(
    PositionBatch batch,
  ) async => PositionBatchResult(
    accepted: 0,
    duplicates: 0,
    rejected: batch.positions.length,
    lastSeq: batch.positions.last.seq,
    shiftClosed: true,
  );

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

final class FakeGps implements GpsSource {
  final List<Duration> requestedIntervals = [];
  bool serviceEnabled = true;
  StreamController<GpsFix>? _controller;

  int get listenCount => requestedIntervals.length;

  bool get hasListener => _controller?.hasListener ?? false;

  @override
  Stream<GpsFix> fixes({required Duration interval}) {
    requestedIntervals.add(interval);
    final controller = StreamController<GpsFix>();
    _controller = controller;
    return controller.stream;
  }

  @override
  Future<bool> isServiceEnabled() async => serviceEnabled;

  void emit(GpsFix fix) => _controller!.add(fix);

  void fail(Object error) => _controller!.addError(error);

  Future<void> end() => _controller!.close();
}

final class FakeClock {
  FakeClock(this.current);

  DateTime current;

  DateTime now() => current;

  void advance(Duration duration) => current = current.add(duration);
}

final class FakeTrackingBridge implements TrackingBridge {
  FakeTrackingBridge({this.running = false});

  bool running;
  Exception? startError;
  Completer<void>? startGate;
  Completer<void>? finishGate;
  bool runsAfterStart = true;
  StopReason? finishReason = StopReason.ended;
  final List<String> calls = [];
  final StreamController<ServiceMessage> _messages =
      StreamController.broadcast();

  @override
  Stream<ServiceMessage> get messages => _messages.stream;

  void emit(ServiceMessage message) => _messages.add(message);

  @override
  Future<bool> isRunning() async => running;

  @override
  Future<void> start() async {
    calls.add('start');
    if (startGate case final gate?) await gate.future;
    if (startError case final error?) throw error;
    running = runsAfterStart;
  }

  @override
  Future<StopReason?> finish() async {
    calls.add('finish');
    if (finishGate case final gate?) await gate.future;
    final wasRunning = running;
    running = false;
    return wasRunning ? finishReason : null;
  }

  @override
  Future<void> stop() async {
    calls.add('stop');
    running = false;
  }

  @override
  void requestStatus() => calls.add('requestStatus');

  @override
  void sendNow() => calls.add('sendNow');

  @override
  void dispose() => unawaited(_messages.close());
}
