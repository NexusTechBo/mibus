import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/auth_controller.dart';
import 'package:mibus_chofer/src/permissions/permission_gateway.dart';
import 'package:mibus_chofer/src/shift/shift_controller.dart';
import 'package:mibus_chofer/src/shift/shift_messages.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_chofer/src/tracking/tracking_controller.dart';

import '../auth/fakes.dart';
import '../shift/shift_harness.dart';

TrackingStatus _status(TrackingState state) => TrackingStatus(
  state: state,
  sessionId: 'session-1',
  startedAt: shiftStartedAt,
  pending: 3,
);

void main() {
  late ShiftHarness harness;
  late ProviderContainer container;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
  });

  tearDown(() {
    container.dispose();
    harness.dispose();
  });

  Future<TrackingController> boot({bool withShift = false}) async {
    if (withShift) harness.backend.activeShift = shiftJson();
    container = ProviderContainer(overrides: harness.overrides);
    container.read(authControllerProvider);
    await pumpEventQueue();
    container
      ..listen(shiftControllerProvider, (_, _) {})
      ..listen(trackingControllerProvider, (_, _) {});
    await pumpEventQueue();
    return container.read(trackingControllerProvider.notifier);
  }

  TrackingView view() => container.read(trackingControllerProvider);

  Future<void> emit(ServiceMessage message) async {
    harness.bridge.emit(message);
    await pumpEventQueue();
  }

  test('reads whether the service runs and asks it for a status', () async {
    await boot();

    expect(view().running, isTrue);
    expect(harness.bridge.calls, contains('requestStatus'));
  });

  test('a stopped service is reported as not running', () async {
    harness.bridge.running = false;

    await boot();

    expect(view().running, isFalse);
    expect(harness.bridge.calls, isNot(contains('requestStatus')));
  });

  test('start marks it running and remembers whether it resumed', () async {
    harness.bridge.running = false;
    final controller = await boot();

    expect(await controller.start(resumed: true), isTrue);

    expect(view().running, isTrue);
    expect(view().resumed, isTrue);

    controller.dismissResumed();

    expect(view().resumed, isFalse);
  });

  test('a started service is asked to send a position now', () async {
    harness.bridge.running = false;
    final controller = await boot();

    await controller.start();

    expect(harness.bridge.calls, contains('sendNow'));
  });

  test('sendNow is not sent to a stopped service', () async {
    harness.bridge.running = false;
    final controller = await boot();

    controller.sendNow();

    expect(harness.bridge.calls, isNot(contains('sendNow')));
  });

  test('two starts at once share the same attempt', () async {
    harness.bridge.running = false;
    final controller = await boot();
    final gate = harness.bridge.startGate = Completer();

    final first = controller.start();
    final second = controller.start();
    expect(view().starting, isTrue);
    gate.complete();

    expect(await Future.wait([first, second]), [true, true]);
    expect(harness.bridge.calls.where((call) => call == 'start'), hasLength(1));
    expect(view().starting, isFalse);
  });

  test('a failed start leaves the error to retry', () async {
    harness.bridge
      ..running = false
      ..startError = Exception('servicio');
    final controller = await boot();

    expect(await controller.start(), isFalse);

    expect(view().running, isFalse);
    expect(view().starting, isFalse);
    expect(view().startError, ShiftNotices.trackingStartFailed);
  });

  test('status messages update the view', () async {
    await boot();

    await emit(StatusMessage(_status(TrackingState.offline)));

    expect(view().status?.state, TrackingState.offline);
    expect(view().status?.pending, 3);
  });

  test(
    'a stopped message of the previous service is ignored while starting',
    () async {
      harness.bridge.running = false;
      final controller = await boot();
      final gate = harness.bridge.startGate = Completer();

      final started = controller.start();
      await emit(const StoppedMessage(StopReason.error));
      await emit(StatusMessage(_status(TrackingState.offline)));
      gate.complete();
      await started;

      expect(view().running, isTrue);
      expect(view().lastStop, isNull);
      expect(view().startError, isNull);
      expect(view().status, isNull);
    },
  );

  test('a stopped(shiftClosed) of the previous service does not close the new shift', () async {
    harness.bridge.running = false;
    final controller = await boot(withShift: true);
    final gate = harness.bridge.startGate = Completer();

    final started = controller.start();
    await emit(const StoppedMessage(StopReason.shiftClosed));
    gate.complete();
    await started;

    expect(container.read(shiftControllerProvider).onShift, isTrue);
    expect(container.read(shiftControllerProvider).notice, isNull);
  });

  test('stopped messages while finishing are ignored', () async {
    final controller = await boot(withShift: true);
    final gate = harness.bridge.finishGate = Completer();
    final finishing = controller.finish();
    await emit(const StoppedMessage(StopReason.shiftClosed));
    gate.complete();

    expect(await finishing, StopReason.ended);
    expect(view().running, isFalse);
    expect(view().lastStop, StopReason.ended);
    expect(container.read(shiftControllerProvider).onShift, isTrue);
  });

  test('stopped(error) shows the retry message', () async {
    await boot();

    await emit(const StoppedMessage(StopReason.error));

    expect(view().running, isFalse);
    expect(view().lastStop, StopReason.error);
    expect(view().startError, ShiftNotices.trackingStoppedWithError);
  });

  test(
    'stopped(shiftClosed) closes the shift without finishing again',
    () async {
      await boot(withShift: true);
      expect(container.read(shiftControllerProvider).onShift, isTrue);
      harness.backend.activeShift = null;

      await emit(const StoppedMessage(StopReason.shiftClosed));

      final shift = container.read(shiftControllerProvider);
      expect(shift.onShift, isFalse);
      expect(shift.notice, ShiftNotices.shiftClosed);
      expect(harness.bridge.calls, isNot(contains('finish')));
    },
  );

  test('ensureRunning does not restart a running service', () async {
    final controller = await boot(withShift: true);
    harness.bridge.calls.clear();

    await controller.ensureRunning();

    expect(harness.bridge.calls, ['requestStatus']);
  });

  test('ensureRunning with location denied explains why', () async {
    final controller = await boot(withShift: true);
    harness.bridge
      ..running = false
      ..calls.clear();
    harness.gateway.access = LocationAccess.denied;

    await controller.ensureRunning();

    expect(harness.bridge.calls, isNot(contains('start')));
    expect(
      view().startError,
      'MiBus necesita permiso de ubicación para iniciar.',
    );
  });

  test('ensureRunning restarts a stopped service as resumed', () async {
    final controller = await boot(withShift: true);
    harness.bridge.running = false;

    await controller.ensureRunning();

    expect(harness.bridge.calls, contains('start'));
    expect(view().resumed, isTrue);
  });

  test('ensureRunning without a shift does not start the service', () async {
    harness.bridge.running = false;
    final controller = await boot();

    await controller.ensureRunning();

    expect(harness.bridge.calls, isNot(contains('start')));
    expect(view().running, isFalse);
  });

  test(
    'ensureRunning does not restart the service while the shift ends',
    () async {
      final controller = await boot(withShift: true);
      final endReply = Completer<FakeReply>();
      harness.backend.overrides[FakeShiftBackend.endPath('shift-1')] = (_) =>
          endReply.future;
      final ending = container.read(shiftControllerProvider.notifier).end();
      await pumpEventQueue();
      expect(container.read(shiftControllerProvider).ending, isTrue);
      harness.bridge.calls.clear();

      await controller.ensureRunning();

      expect(harness.bridge.calls, isNot(contains('start')));
      endReply.complete(FakeReply(200, shiftJson(status: 'Ended')));
      await ending;
    },
  );

  test('ensureRunning re-checks the shift after waiting', () async {
    final controller = await boot(withShift: true);
    harness.bridge
      ..running = false
      ..calls.clear();

    final ensuring = controller.ensureRunning();
    final ending = container.read(shiftControllerProvider.notifier).end();
    await Future.wait([ensuring, ending]);
    await pumpEventQueue();

    expect(harness.bridge.calls, isNot(contains('start')));
    expect(harness.bridge.running, isFalse);
    expect(container.read(shiftControllerProvider).onShift, isFalse);
  });

  test('finish during a start waits for it and stops the service', () async {
    harness.bridge.running = false;
    final controller = await boot();
    final gate = harness.bridge.startGate = Completer();

    final started = controller.start();
    final finished = controller.finish();
    await pumpEventQueue();
    expect(harness.bridge.calls, isNot(contains('finish')));
    gate.complete();
    await started;
    await finished;

    expect(
      harness.bridge.calls.where((call) => call == 'start' || call == 'finish'),
      ['start', 'finish'],
    );
    expect(harness.bridge.running, isFalse);
    expect(view().running, isFalse);
    expect(view().starting, isFalse);
    expect(harness.bridge.calls, isNot(contains('sendNow')));
  });

  test(
    'a stopped message right after the new service starts is honored',
    () async {
      harness.bridge.running = false;
      final controller = await boot();
      var emitted = false;
      container.listen(trackingControllerProvider, (_, next) {
        if (next.running && !emitted) {
          emitted = true;
          harness.bridge.emit(const StoppedMessage(StopReason.error));
        }
      });

      await controller.start();
      await pumpEventQueue();

      expect(emitted, isTrue);
      expect(view().running, isFalse);
      expect(view().lastStop, StopReason.error);
      expect(view().startError, ShiftNotices.trackingStoppedWithError);
    },
  );

  test('a service stopped while starting is checked again', () async {
    harness.bridge
      ..running = false
      ..runsAfterStart = false;
    final controller = await boot();
    final gate = harness.bridge.startGate = Completer();

    final started = controller.start();
    await emit(const StoppedMessage(StopReason.error));
    gate.complete();

    expect(await started, isFalse);
    expect(view().running, isFalse);
    expect(view().starting, isFalse);
    expect(view().startError, ShiftNotices.trackingStartFailed);
  });

  test('finish without a stop reason still leaves it stopped', () async {
    final controller = await boot();
    final bridge = harness.bridge..finishReason = null;

    expect(await controller.finish(), isNull);

    expect(bridge.calls, contains('finish'));
    expect(view().running, isFalse);
  });
}
