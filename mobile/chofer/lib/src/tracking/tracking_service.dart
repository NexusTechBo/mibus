import 'dart:async';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';

import 'tracking_stats.dart';
import 'tracking_task_handler.dart';

/// A failed start or stop of the tracking service.
final class TrackingServiceException implements Exception {
  /// Creates an exception with a [message] for the UI.
  const TrackingServiceException(this.message);

  /// A short description in Spanish.
  final String message;

  @override
  String toString() => message;
}

/// Controls the tracking foreground service from the UI isolate.
abstract interface class TrackingService {
  /// The stats sent by the running service.
  Stream<TrackingStats> get stats;

  /// Whether the service is running.
  Future<bool> isRunning();

  /// Starts the service.
  ///
  /// Throws a [TrackingServiceException] if Android refuses to start it.
  Future<void> start();

  /// Stops the service; it stops sending positions right away.
  Future<void> stop();

  /// Asks the running service to send its stats now.
  void requestStats();

  /// Stops listening to the service (the service keeps running).
  void dispose();
}

/// A [TrackingService] backed by `flutter_foreground_task`.
///
/// Call `FlutterForegroundTask.initCommunicationPort()` in `main` before
/// creating it.
final class ForegroundTrackingService implements TrackingService {
  /// Configures the plugin and starts listening to the service.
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
        // Notification and stats refresh; the GPS has its own 5 s interval.
        eventAction: ForegroundTaskEventAction.repeat(15000),
        autoRunOnBoot: false,
        autoRunOnMyPackageReplaced: false,
        // Keeps the CPU awake with the screen off so timers and sends run.
        allowWakeLock: true,
        allowWifiLock: false,
      ),
    );
    FlutterForegroundTask.addTaskDataCallback(_onData);
  }

  /// The id of the service notification.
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
    } on FormatException {
      // Ignore messages from an older version of the service.
    }
  }
}
