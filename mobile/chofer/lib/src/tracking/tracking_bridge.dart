import 'dart:async';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';

import 'protocol.dart';
import 'tracking_notification.dart';
import 'tracking_task_handler.dart';

final class TrackingServiceException implements Exception {
  const TrackingServiceException(this.message);

  final String message;

  @override
  String toString() => message;
}

abstract interface class TrackingBridge {
  Stream<ServiceMessage> get messages;

  Future<bool> isRunning();

  Future<void> start();

  Future<StopReason?> finish();

  Future<void> stop();

  void requestStatus();

  void sendNow();

  void dispose();
}

final class ForegroundTrackingBridge implements TrackingBridge {
  ForegroundTrackingBridge({
    this.finishTimeout = const Duration(seconds: 15),
    this.stopTimeout = const Duration(seconds: 5),
  }) {
    FlutterForegroundTask.init(
      androidNotificationOptions: AndroidNotificationOptions(
        channelId: 'mibus_tracking',
        channelName: 'Ubicación del turno',
        channelDescription:
            'Aviso fijo mientras MiBus comparte tu ubicación durante el turno.',
        channelImportance: NotificationChannelImportance.LOW,
        priority: NotificationPriority.LOW,
        onlyAlertOnce: true,
      ),
      iosNotificationOptions: const IOSNotificationOptions(
        showNotification: false,
        playSound: false,
      ),
      foregroundTaskOptions: ForegroundTaskOptions(
        eventAction: ForegroundTaskEventAction.repeat(15000),
        autoRunOnBoot: false,
        autoRunOnMyPackageReplaced: false,
        allowWakeLock: true,
        allowWifiLock: false,
      ),
    );
    FlutterForegroundTask.addTaskDataCallback(_onData);
  }

  static const int serviceId = 105;

  final Duration finishTimeout;

  final Duration stopTimeout;

  final _messages = StreamController<ServiceMessage>.broadcast();

  @override
  Stream<ServiceMessage> get messages => _messages.stream;

  @override
  Future<bool> isRunning() => FlutterForegroundTask.isRunningService;

  @override
  Future<void> start() async {
    await stop();
    final result = await FlutterForegroundTask.startService(
      serviceId: serviceId,
      serviceTypes: const [ForegroundServiceTypes.location],
      notificationTitle: trackingNotificationTitle,
      notificationText: 'Buscando señal de GPS…',
      notificationIcon: trackingNotificationIcon,
      callback: startTrackingCallback,
    );
    if (result case ServiceRequestFailure(:final error)) {
      throw TrackingServiceException('No se pudo iniciar el servicio: $error');
    }
  }

  @override
  Future<StopReason?> finish() async {
    if (!await isRunning()) return null;
    final stopped = _nextStop(finishTimeout);
    FlutterForegroundTask.sendDataToTask(const FinishMessage().toMap());
    final reason = await stopped;
    await stop();
    return reason;
  }

  @override
  Future<void> stop() async {
    if (!await isRunning()) return;
    final stopped = _nextStop(stopTimeout);
    final result = await FlutterForegroundTask.stopService();
    if (result case ServiceRequestFailure(:final error)) {
      if (!await isRunning()) return;
      throw TrackingServiceException('No se pudo detener el servicio: $error');
    }
    await stopped;
  }

  Future<StopReason?> _nextStop(Duration timeout) => messages
      .where((message) => message is StoppedMessage)
      .cast<StoppedMessage>()
      .first
      .then<StopReason?>((message) => message.reason)
      .timeout(timeout, onTimeout: () => null);

  @override
  void requestStatus() => FlutterForegroundTask.sendDataToTask(
    const RequestStatusMessage().toMap(),
  );

  @override
  void sendNow() =>
      FlutterForegroundTask.sendDataToTask(const SendNowMessage().toMap());

  @override
  void dispose() {
    FlutterForegroundTask.removeTaskDataCallback(_onData);
    unawaited(_messages.close());
  }

  void _onData(Object data) {
    if (_messages.isClosed) return;
    final message = ServiceMessage.fromMap(data);
    if (message != null) _messages.add(message);
  }
}
