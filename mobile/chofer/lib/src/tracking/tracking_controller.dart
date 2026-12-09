import 'dart:async';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../app/providers.dart';
import '../permissions/permission_providers.dart';
import '../shift/shift_controller.dart';
import '../shift/shift_messages.dart';
import '../shift/start_timings.dart';
import 'protocol.dart';
import 'tracking_bridge.dart';
import 'tracking_providers.dart';

final class TrackingView {
  const TrackingView({
    this.running = false,
    this.starting = false,
    this.status,
    this.lastStop,
    this.startError,
    this.resumed = false,
  });

  final bool running;

  final bool starting;

  final TrackingStatus? status;

  final StopReason? lastStop;

  final String? startError;

  final bool resumed;

  TrackingView copyWith({
    bool? running,
    bool? starting,
    Object? status = _keep,
    Object? lastStop = _keep,
    Object? startError = _keep,
    bool? resumed,
  }) => TrackingView(
    running: running ?? this.running,
    starting: starting ?? this.starting,
    status: identical(status, _keep) ? this.status : status as TrackingStatus?,
    lastStop: identical(lastStop, _keep)
        ? this.lastStop
        : lastStop as StopReason?,
    startError: identical(startError, _keep)
        ? this.startError
        : startError as String?,
    resumed: resumed ?? this.resumed,
  );
}

const Object _keep = Object();

final minimizeAppProvider = Provider<void Function()>(
  (ref) => FlutterForegroundTask.minimizeApp,
);

final trackingControllerProvider =
    NotifierProvider<TrackingController, TrackingView>(TrackingController.new);

final class TrackingController extends Notifier<TrackingView> {
  StreamSubscription<ServiceMessage>? _messages;
  Future<bool>? _starting;
  bool _finishing = false;
  bool _awaitingBridgeStart = false;
  bool _stoppedWhileStarting = false;
  int _finishRequests = 0;
  DateTime? _awaitingFirstStatusSince;

  TrackingBridge get _bridge => ref.read(trackingBridgeProvider);

  @override
  TrackingView build() {
    final bridge = ref.watch(trackingBridgeProvider);
    _messages = bridge.messages.listen(_onMessage);
    ref.onDispose(() => unawaited(_messages?.cancel()));
    unawaited(Future.microtask(refresh));
    return const TrackingView();
  }

  Future<void> refresh() async {
    if (!ref.mounted || _starting != null || _finishing) return;
    final bool running;
    try {
      running = await _bridge.isRunning();
    } on Exception {
      return;
    }
    if (!ref.mounted) return;
    state = state.copyWith(running: running);
    if (running) _bridge.requestStatus();
  }

  Future<bool> start({bool resumed = false}) {
    final running = _starting;
    if (running != null) return running;
    final future = _start(resumed);
    _starting = future;
    return future.whenComplete(() => _starting = null);
  }

  Future<void> ensureRunning({bool resumed = true}) async {
    if (!_shouldRun) return;
    final bool running;
    try {
      running = await _bridge.isRunning();
    } on Exception {
      return;
    }
    if (!ref.mounted || !_shouldRun) return;
    if (running) {
      state = state.copyWith(running: true);
      _bridge.requestStatus();
      return;
    }
    final summary = await ref
        .read(permissionSummaryProvider.notifier)
        .refresh();
    if (!ref.mounted || !_shouldRun) return;
    if (summary == null || !summary.canTrack) {
      state = state.copyWith(
        running: false,
        startError:
            summary?.blockingReason ??
            'No se pudo revisar los permisos de ubicación.',
      );
      return;
    }
    await start(resumed: resumed);
  }

  Future<StopReason?> finish() async {
    _finishing = true;
    _finishRequests++;
    StopReason? reason;
    try {
      if (_starting case final starting?) await starting;
      reason = await _bridge.finish();
    } on Exception {
      try {
        await _bridge.stop();
      } on Exception catch (_) {}
    } finally {
      _finishing = false;
    }
    if (ref.mounted) state = TrackingView(lastStop: reason);
    return reason;
  }

  void sendNow() {
    if (!state.running || _starting != null || _finishing) return;
    _bridge.sendNow();
  }

  void dismissResumed() => state = state.copyWith(resumed: false);

  bool get _shouldRun {
    if (_starting != null || _finishing) return false;
    final shift = ref.read(shiftControllerProvider);
    return shift.onShift && !shift.ending;
  }

  DateTime _now() => ref.read(clockProvider)().toUtc();

  Future<bool> _start(bool resumed) async {
    final finishRequests = _finishRequests;
    final startedAt = _now();
    _awaitingFirstStatusSince = null;
    state = state.copyWith(starting: true, startError: null);
    _awaitingBridgeStart = true;
    _stoppedWhileStarting = false;
    try {
      await _bridge.start();
    } on Exception {
      _awaitingBridgeStart = false;
      _failStart();
      return false;
    }
    _awaitingBridgeStart = false;
    if (ref.mounted) {
      ref
          .read(startTimingsProvider.notifier)
          .serviceStarted(_now().difference(startedAt));
      _awaitingFirstStatusSince = startedAt;
    }
    if (_stoppedWhileStarting && !await _isRunning()) {
      _failStart();
      return false;
    }
    if (ref.mounted && finishRequests == _finishRequests) {
      state = TrackingView(running: true, resumed: resumed);
      _bridge.sendNow();
    }
    return true;
  }

  Future<bool> _isRunning() async {
    try {
      return await _bridge.isRunning();
    } on Exception {
      return false;
    }
  }

  void _failStart() {
    if (!ref.mounted) return;
    state = state.copyWith(
      running: false,
      starting: false,
      startError: ShiftNotices.trackingStartFailed,
    );
  }

  void _onMessage(ServiceMessage message) {
    if (_awaitingBridgeStart) {
      if (message is StoppedMessage) _stoppedWhileStarting = true;
      return;
    }
    switch (message) {
      case StatusMessage(:final status):
        state = state.copyWith(status: status);
        if (_awaitingFirstStatusSince case final since?) {
          _awaitingFirstStatusSince = null;
          ref
              .read(startTimingsProvider.notifier)
              .firstStatus(_now().difference(since));
        }
      case StoppedMessage(:final reason):
        if (_finishing) return;
        state = state.copyWith(
          running: false,
          lastStop: reason,
          startError: reason == StopReason.error
              ? ShiftNotices.trackingStoppedWithError
              : state.startError,
        );
        switch (reason) {
          case StopReason.shiftClosed:
            ref
                .read(shiftControllerProvider.notifier)
                .closedByServer(stopTracking: false);
          case StopReason.authLost:
            unawaited(_confirmSessionEnded());
          case StopReason.ended || StopReason.error:
            break;
        }
    }
  }

  Future<void> _confirmSessionEnded() async {
    try {
      await ref.read(tokenRefresherProvider).validAccessToken();
    } on Exception catch (_) {}
  }
}
