import 'dart:async';
import 'dart:io';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:path_provider/path_provider.dart';

import '../config.dart';
import 'gps_source.dart';
import 'http_position_transport.dart';
import 'position_log.dart';
import 'position_transport.dart';
import 'session_id.dart';
import 'signalr_position_transport.dart';
import 'tracking_session.dart';
import 'tracking_stats.dart';

/// The message the UI sends to ask the service for fresh stats.
const String requestStatsMessage = 'requestStats';

/// The entry point of the foreground service isolate.
///
/// Must be a top-level function annotated with `vm:entry-point`, as
/// `flutter_foreground_task` requires.
@pragma('vm:entry-point')
void startTrackingCallback() {
  FlutterForegroundTask.setTaskHandler(TrackingTaskHandler());
}

/// Builds the [PositionTransport] chosen at build time.
PositionTransport createConfiguredTransport({
  TransportKind? kind,
  Uri? baseUri,
  String token = deviceToken,
}) {
  final uri = baseUri ?? mibusApiBaseUri;
  return switch (kind ?? configuredTransport ?? TransportKind.http) {
    TransportKind.http => HttpPositionTransport(
      baseUri: uri,
      deviceToken: token,
    ),
    TransportKind.signalr => SignalRPositionTransport.forBackend(
      baseUri: uri,
      deviceToken: token,
    ),
  };
}

/// Creates the session of a service start; replaceable in tests.
typedef TrackingSessionFactory = Future<TrackingSession> Function(
  void Function(TrackingStats stats) onStats,
);

/// Runs a [TrackingSession] inside the foreground service isolate.
///
/// Every 15 s (the repeat event) it updates the persistent notification
/// with `Última posición hace N s · Pendientes: N` and sends the stats to
/// the UI. A new session id is generated on every service start.
class TrackingTaskHandler extends TaskHandler {
  /// Creates the handler; pass [sessionFactory] and [now] in tests.
  TrackingTaskHandler({
    TrackingSessionFactory? sessionFactory,
    DateTime Function()? now,
    this.sendToMain = FlutterForegroundTask.sendDataToMain,
    this.updateNotification = _updateNotification,
  }) : _sessionFactory = sessionFactory ?? _createDefaultSession,
       _now = now ?? DateTime.now;

  final TrackingSessionFactory _sessionFactory;
  final DateTime Function() _now;

  /// Sends a message to the UI isolate.
  final void Function(Object data) sendToMain;

  /// Replaces the text of the persistent notification.
  final Future<void> Function(String text) updateNotification;

  TrackingSession? _session;
  DateTime _lastStatsSentAt = DateTime.fromMillisecondsSinceEpoch(0);
  Timer? _pendingStats;

  @override
  Future<void> onStart(DateTime timestamp, TaskStarter starter) async {
    final session = await _sessionFactory(_onStats);
    _session = session;
    session.start();
  }

  @override
  void onRepeatEvent(DateTime timestamp) {
    final session = _session;
    if (session == null) return;
    unawaited(session.tick());
    unawaited(
      updateNotification(trackingNotificationText(session.stats, _now())),
    );
    _send(session.stats);
  }

  @override
  Future<void> onDestroy(DateTime timestamp, bool isTimeout) async {
    final session = _session;
    _session = null;
    _pendingStats?.cancel();
    if (session == null) return;
    await session.stop();
    _send(session.stats);
  }

  @override
  void onReceiveData(Object data) {
    final session = _session;
    if (data == requestStatsMessage && session != null) _send(session.stats);
  }

  void _onStats(TrackingStats stats) {
    // The GPS and the sender change the stats several times per reading;
    // at most one message per second, always ending with the latest one.
    if (_pendingStats != null) return;
    const minGap = Duration(seconds: 1);
    final wait = minGap - _now().difference(_lastStatsSentAt);
    if (wait <= Duration.zero) {
      _send(stats);
      return;
    }
    _pendingStats = Timer(wait, () {
      _pendingStats = null;
      final session = _session;
      if (session != null) _send(session.stats);
    });
  }

  void _send(TrackingStats stats) {
    _lastStatsSentAt = _now();
    sendToMain(stats.toMap());
  }

  static Future<void> _updateNotification(String text) async {
    await FlutterForegroundTask.updateService(notificationText: text);
  }

  static Future<TrackingSession> _createDefaultSession(
    void Function(TrackingStats stats) onStats,
  ) async {
    final sessionId = generateSessionId();
    final startedAt = DateTime.now().toUtc();
    final log = await _openLog(sessionId, startedAt);
    return TrackingSession(
      gps: const GeolocatorGpsSource(),
      transport: createConfiguredTransport(),
      sessionId: sessionId,
      log: log,
      onStats: onStats,
    );
  }

  /// Opens the CSV in the app-specific external directory
  /// (`/sdcard/Android/data/<package>/files/poc/`), readable with
  /// `adb pull` without root. Falls back to the internal support directory.
  static Future<PositionLog> _openLog(
    String sessionId,
    DateTime startedAt,
  ) async {
    try {
      final base =
          await getExternalStorageDirectory() ??
          await getApplicationSupportDirectory();
      return await CsvPositionLog.create(
        directory: Directory.fromUri(base.uri.resolve('poc/')),
        sessionId: sessionId,
        startedAt: startedAt,
      );
    } on Exception {
      // Tracking must keep working even if the CSV cannot be created.
      return const NullPositionLog();
    }
  }
}
