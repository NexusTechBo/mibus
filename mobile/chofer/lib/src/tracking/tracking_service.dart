import 'dart:async';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';

import 'tracking_stats.dart';
import 'tracking_task_handler.dart';

final class TrackingServiceException implements Exception {
  const TrackingServiceException(this.message);

  final String message;

  @override
  String toString() => message;
}

abstract interface class TrackingService {
  Stream<TrackingStats> get stats;

  Future<bool> isRunning();

  Future<void> start();

  Future<void> stop();

  void requestStats();

  void dispose();
}

final class ForegroundTrackingService implements TrackingService {
  ForegroundTrackingService() {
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

  final _stats = StreamController<TrackingStats>.broadcast();

  @override
  Stream<TrackingStats> get stats => _stats.stream;

  @override
  Future<bool> isRunning() => FlutterForegroundTask.isRunningService;

  @override
  Future<void> start() async {
    final result = await FlutterForegroundTask.startService(
      serviceId: serviceId,
      serviceTypes: const [ForegroundServiceTypes.location],
      notificationTitle: 'MiBus está compartiendo tu ubicación',
      notificationText: 'Esperando GPS · Pendientes: 0',
      callback: startTrackingCallback,
    );
    if (result case ServiceRequestFailure(:final error)) {
      throw TrackingServiceException('No se pudo iniciar el servicio: $error');
    }
  }

  @override
  Future<void> stop() async {
    final result = await FlutterForegroundTask.stopService();
    if (result case ServiceRequestFailure(:final error)) {
      throw TrackingServiceException('No se pudo detener el servicio: $error');
    }
  }

  @override
  void requestStats() =>
      FlutterForegroundTask.sendDataToTask(requestStatsMessage);

  @override
  void dispose() {
    FlutterForegroundTask.removeTaskDataCallback(_onData);
    unawaited(_stats.close());
  }

  void _onData(Object data) {
    if (!TrackingStats.isStatsMessage(data) || _stats.isClosed) return;
    try {
      _stats.add(TrackingStats.fromMap(data as Map<Object?, Object?>));
    } on FormatException catch (_) {}
  }
}
