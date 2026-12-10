import 'dart:async';
import 'dart:developer' as developer;

import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import '../auth/api_client.dart';
import '../auth/session_store.dart';
import '../auth/token_refresher.dart';
import '../device/device_identity.dart';
import '../storage/local_db.dart';
import '../storage/local_db_file.dart';
import 'gps_source.dart';
import 'protocol.dart';
import 'session_id.dart';
import 'shift_verifier.dart';
import 'signalr_position_transport.dart';
import 'sqlite_position_queue.dart';
import 'tracking_engine.dart';
import 'tracking_notification.dart';

@pragma('vm:entry-point')
void startTrackingCallback() {
  FlutterForegroundTask.setTaskHandler(TrackingTaskHandler());
}

final class TrackingCallbacks {
  const TrackingCallbacks({
    required this.onStatus,
    required this.onStopped,
    required this.onSessionEnded,
  });

  final void Function(TrackingStatus status) onStatus;

  final void Function(StopReason reason) onStopped;

  final void Function(SessionEndReason reason) onSessionEnded;
}

final class TrackingRuntime {
  const TrackingRuntime({required this.engine, required this.dispose});

  final TrackingEngine engine;

  final Future<void> Function() dispose;
}

typedef TrackingRuntimeFactory = Future<TrackingRuntime?> Function(
  TrackingCallbacks callbacks,
);

class TrackingTaskHandler extends TaskHandler {
  TrackingTaskHandler({
    TrackingRuntimeFactory? runtimeFactory,
    DateTime Function()? now,
    this.sendToMain = FlutterForegroundTask.sendDataToMain,
    this.updateNotification = _updateNotification,
    this.stopService = _stopService,
    this.statusInterval = const Duration(seconds: 1),
    this.finalNoticeDuration = defaultFinalNoticeDuration,
  }) : _runtimeFactory = runtimeFactory ?? createDefaultTrackingRuntime,
       _now = now ?? DateTime.now;

  static const Duration defaultFinalNoticeDuration = Duration(seconds: 60);

  final TrackingRuntimeFactory _runtimeFactory;
  final DateTime Function() _now;

  final void Function(Object data) sendToMain;

  final Future<void> Function(String text) updateNotification;

  final Future<void> Function() stopService;

  final Duration statusInterval;

  final Duration finalNoticeDuration;

  TrackingRuntime? _runtime;
  TrackingState? _notifiedState;
  String? _notificationText;
  DateTime _lastStatusSentAt = DateTime.fromMillisecondsSinceEpoch(0);
  Timer? _pendingStatus;
  Timer? _finalNotice;
  StopReason? _stopReason;
  bool _destroyed = false;
  bool _sendNowRequested = false;

  TrackingEngine? get engine => _runtime?.engine;

  @override
  Future<void> onStart(DateTime timestamp, TaskStarter starter) async {
    final TrackingRuntime? runtime;
    try {
      runtime = await _runtimeFactory(
        TrackingCallbacks(
          onStatus: _onStatus,
          onStopped: _onStopped,
          onSessionEnded: (_) => unawaited(_runtime?.engine.markAuthLost()),
        ),
      );
    } on Object catch (error, stack) {
      developer.log(
        'No se pudo iniciar el envío de ubicación',
        name: 'mibus.tracking',
        error: error,
        stackTrace: stack,
      );
      await _stopWithoutEngine(StopReason.error, startFailedNotificationText);
      return;
    }
    if (_destroyed) {
      await runtime?.dispose();
      return;
    }
    if (runtime == null) {
      await _stopWithoutEngine(StopReason.authLost, authLostNotificationText);
      return;
    }
    _runtime = runtime;
    runtime.engine.start();
    if (_sendNowRequested) {
      _sendNowRequested = false;
      runtime.engine.sendNow();
    }
    if (starter == TaskStarter.system) {
      unawaited(runtime.engine.verifyShift());
    }
  }

  @override
  void onRepeatEvent(DateTime timestamp) {
    final engine = this.engine;
    if (engine == null || !engine.isRunning) return;
    unawaited(_tick(engine));
  }

  @override
  void onReceiveData(Object data) {
    final engine = this.engine;
    switch (UiMessage.fromMap(data)) {
      case RequestStatusMessage():
        if (engine != null) _sendStatus(engine.status);
      case FinishMessage():
        if (engine != null && engine.isRunning) {
          unawaited(engine.finish());
        } else {
          _sendStopped(_stopReason ?? StopReason.ended);
        }
      case SendNowMessage():
        if (engine != null) {
          engine.sendNow();
        } else {
          _sendNowRequested = true;
        }
      case null:
        break;
    }
  }

  @override
  Future<void> onDestroy(DateTime timestamp, bool isTimeout) async {
    _destroyed = true;
    _pendingStatus?.cancel();
    _pendingStatus = null;
    _finalNotice?.cancel();
    _finalNotice = null;
    final runtime = _runtime;
    _runtime = null;
    if (runtime != null) {
      await runtime.engine.stop();
      _sendStatus(runtime.engine.status);
    }
    _sendStopped(_stopReason ?? StopReason.ended);
    await runtime?.dispose();
  }

  Future<void> _tick(TrackingEngine engine) async {
    await engine.tick();
    final status = engine.status;
    _notifiedState = status.state;
    await _notify(trackingNotificationText(status));
    _sendStatus(status);
  }

  void _onStatus(TrackingStatus status) {
    if (status.state != _notifiedState) {
      _notifiedState = status.state;
      unawaited(_notify(trackingNotificationText(status)));
      _sendStatus(status);
      return;
    }
    if (_pendingStatus != null) return;
    final wait = statusInterval - _now().difference(_lastStatusSentAt);
    if (wait <= Duration.zero) {
      _sendStatus(status);
      return;
    }
    _pendingStatus = Timer(wait, () {
      _pendingStatus = null;
      final engine = this.engine;
      if (engine != null) _sendStatus(engine.status);
    });
  }

  void _onStopped(StopReason reason) {
    _stopReason ??= reason;
    final engine = this.engine;
    if (engine != null) _sendStatus(engine.status);
    _sendStopped(reason);
    switch (reason) {
      case StopReason.ended:
        break;
      case StopReason.shiftClosed || StopReason.authLost:
        _scheduleStopAfterFinalNotice();
      case StopReason.error:
        unawaited(_safeStopService());
    }
  }

  Future<void> _stopWithoutEngine(StopReason reason, String text) async {
    _stopReason ??= reason;
    _sendStopped(reason);
    await _notify(text);
    if (reason == StopReason.error) {
      await _safeStopService();
    } else {
      _scheduleStopAfterFinalNotice();
    }
  }

  void _scheduleStopAfterFinalNotice() {
    if (_destroyed || _finalNotice != null) return;
    _finalNotice = Timer(finalNoticeDuration, () {
      _finalNotice = null;
      if (!_destroyed) unawaited(_safeStopService());
    });
  }

  Future<void> _notify(String text) async {
    if (text == _notificationText) return;
    _notificationText = text;
    await _safeUpdateNotification(text);
  }

  void _sendStatus(TrackingStatus status) {
    _pendingStatus?.cancel();
    _pendingStatus = null;
    _lastStatusSentAt = _now();
    sendToMain(StatusMessage(status).toMap());
  }

  void _sendStopped(StopReason reason) {
    sendToMain(StoppedMessage(reason).toMap());
  }

  Future<void> _safeUpdateNotification(String text) async {
    try {
      await updateNotification(text);
    } on Object catch (_) {}
  }

  Future<void> _safeStopService() async {
    try {
      await stopService();
    } on Object catch (_) {}
  }

  static Future<void> _updateNotification(String text) async {
    await FlutterForegroundTask.updateService(notificationText: text);
  }

  static Future<void> _stopService() async {
    await FlutterForegroundTask.stopService();
  }
}

Future<TrackingRuntime?> createDefaultTrackingRuntime(
  TrackingCallbacks callbacks,
) async {
  final db = await openLocalDbFile();
  try {
    final deviceId = DeviceIdentity.loadOrCreateDeviceId(KeyValueStore(db));
    final store = SessionStore(
      const FlutterSecureStore(),
      clearOnReadFailure: false,
    );
    final session = await store.readRetrying();
    if (session == null) {
      db.close();
      return null;
    }
    final baseUri = mibusApiBaseUri;
    final publicDio = createPublicDio(baseUri);
    final retryDio = createPublicDio(baseUri);
    final refresher = TokenRefresher(
      store: store,
      refresh: refreshCallFor(DriverAuthClient(publicDio)),
      deviceId: deviceId,
      onSessionEnded: callbacks.onSessionEnded,
    );
    final authenticatedDio = createAuthenticatedDio(
      baseUri,
      refresher,
      retryDio: retryDio,
    );
    final api = MiBusApi(authenticatedDio);
    final engine = TrackingEngine(
      gps: const GeolocatorGpsSource(),
      transport: SignalRPositionTransport.forBackend(
        baseUri: baseUri,
        accessTokenProvider: refresher.validAccessToken,
      ),
      queue: SqlitePositionQueue(
        db,
        driverId: session.driverId,
        sessionId: generateSessionId(),
      ),
      verifyShift: shiftVerifierFor(api.driverShifts),
      onStatus: callbacks.onStatus,
      onStopped: callbacks.onStopped,
    );
    return TrackingRuntime(
      engine: engine,
      dispose: () async {
        authenticatedDio.close();
        retryDio.close();
        publicDio.close();
        db.close();
      },
    );
  } on Object {
    db.close();
    rethrow;
  }
}
