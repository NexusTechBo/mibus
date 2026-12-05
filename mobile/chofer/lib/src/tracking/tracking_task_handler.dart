import 'dart:async';
import 'dart:io';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:path_provider/path_provider.dart';

import '../auth/api_client.dart';
import '../auth/session_store.dart';
import '../auth/token_refresher.dart';
import '../device/device_identity.dart';
import '../storage/local_db.dart';
import '../storage/local_db_file.dart';
import 'gps_source.dart';
import 'position_log.dart';
import 'position_transport.dart';
import 'session_id.dart';
import 'signalr_position_transport.dart';
import 'tracking_session.dart';
import 'tracking_stats.dart';

const String requestStatsMessage = 'requestStats';

@pragma('vm:entry-point')
void startTrackingCallback() {
  FlutterForegroundTask.setTaskHandler(TrackingTaskHandler());
}

Future<String> readDeviceId() async {
  final db = await openLocalDbFile();
  try {
    return DeviceIdentity.loadOrCreateDeviceId(KeyValueStore(db));
  } finally {
    db.close();
  }
}

Future<void> stopForLostSession() async {
  await FlutterForegroundTask.updateService(
    notificationText: 'Vuelve a iniciar sesión en MiBus',
  );
  await FlutterForegroundTask.stopService();
}

Future<PositionTransport> createSessionTransport(
  Uri baseUri, {
  required String deviceId,
  void Function(SessionEndReason reason)? onSessionEnded,
}) async {
  final refresher = TokenRefresher(
    store: SessionStore(const FlutterSecureStore()),
    refresh: refreshCallFor(DriverAuthClient(createPublicDio(baseUri))),
    deviceId: deviceId,
    onSessionEnded: onSessionEnded,
  );
  return SignalRPositionTransport.forBackend(
    baseUri: baseUri,
    accessTokenProvider: refresher.validAccessToken,
  );
}

typedef TrackingSessionFactory = Future<TrackingSession> Function(
  void Function(TrackingStats stats) onStats,
);

class TrackingTaskHandler extends TaskHandler {
  TrackingTaskHandler({
    TrackingSessionFactory? sessionFactory,
    DateTime Function()? now,
    this.sendToMain = FlutterForegroundTask.sendDataToMain,
    this.updateNotification = _updateNotification,
  }) : _sessionFactory = sessionFactory ?? _createDefaultSession,
       _now = now ?? DateTime.now;

  final TrackingSessionFactory _sessionFactory;
  final DateTime Function() _now;

  final void Function(Object data) sendToMain;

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
      transport: await createSessionTransport(
        mibusApiBaseUri,
        deviceId: await readDeviceId(),
        onSessionEnded: (_) => unawaited(stopForLostSession()),
      ),
      sessionId: sessionId,
      log: log,
      onStats: onStats,
    );
  }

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
      return const NullPositionLog();
    }
  }
}
