import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:timezone/timezone.dart' as tz;

enum NotificationAccess { granted, denied, channelDisabled }

abstract interface class NotificationGateway {
  Future<NotificationAccess> requestPermission();

  Future<bool> openSettings();

  Future<bool> isPending(int id);

  Future<void> show({
    required int id,
    required String title,
    required String body,
  });

  Future<void> schedule({
    required int id,
    required DateTime at,
    required String title,
    required String body,
  });

  Future<void> cancel(int id);
}

final class LocalNotificationGateway implements NotificationGateway {
  LocalNotificationGateway([FlutterLocalNotificationsPlugin? plugin])
    : _plugin = plugin ?? FlutterLocalNotificationsPlugin();

  static const String channelId = 'arrival-alerts';

  static const String channelName = 'Avisos de llegada';

  static const String channelDescription =
      'Te avisa cuando el bus que esperas está por llegar.';

  final FlutterLocalNotificationsPlugin _plugin;
  Future<void>? _initialized;

  static const NotificationDetails _details = NotificationDetails(
    android: AndroidNotificationDetails(
      channelId,
      channelName,
      channelDescription: channelDescription,
      importance: Importance.high,
      priority: Priority.high,
      category: AndroidNotificationCategory.reminder,
    ),
    iOS: DarwinNotificationDetails(
      presentAlert: true,
      presentBanner: true,
      presentSound: true,
    ),
  );

  Future<void> _ensureInitialized() => _initialized ??= _plugin
      .initialize(
        settings: const InitializationSettings(
          android: AndroidInitializationSettings('@drawable/ic_stat_mibus'),
          iOS: DarwinInitializationSettings(
            requestAlertPermission: false,
            requestSoundPermission: false,
            requestBadgePermission: false,
          ),
        ),
      )
      .then((_) {});

  @override
  Future<NotificationAccess> requestPermission() async {
    await _ensureInitialized();
    switch (defaultTargetPlatform) {
      case TargetPlatform.android:
        final android = _plugin
            .resolvePlatformSpecificImplementation<
              AndroidFlutterLocalNotificationsPlugin
            >();
        if (android == null) return NotificationAccess.denied;
        final alreadyEnabled = await android.areNotificationsEnabled() ?? false;
        if (!alreadyEnabled &&
            !(await android.requestNotificationsPermission() ?? false)) {
          return NotificationAccess.denied;
        }
        return await _channelDisabled(android)
            ? NotificationAccess.channelDisabled
            : NotificationAccess.granted;
      case TargetPlatform.iOS:
        final ios = _plugin
            .resolvePlatformSpecificImplementation<
              IOSFlutterLocalNotificationsPlugin
            >();
        final granted =
            await ios?.requestPermissions(alert: true, sound: true) ?? false;
        return granted ? NotificationAccess.granted : NotificationAccess.denied;
      default:
        return NotificationAccess.denied;
    }
  }

  Future<bool> _channelDisabled(
    AndroidFlutterLocalNotificationsPlugin android,
  ) async {
    final channels = await android.getNotificationChannels() ?? const [];
    for (final channel in channels) {
      if (channel.id == channelId) {
        return channel.importance == Importance.none;
      }
    }
    return false;
  }

  @override
  Future<bool> openSettings() async {
    await _ensureInitialized();
    return await _plugin.openAppNotificationSettings() ?? false;
  }

  @override
  Future<bool> isPending(int id) async => (await pendingIds()).contains(id);

  @override
  Future<void> show({
    required int id,
    required String title,
    required String body,
  }) async {
    await _ensureInitialized();
    await _plugin.show(
      id: id,
      title: title,
      body: body,
      notificationDetails: _details,
    );
  }

  @override
  Future<void> schedule({
    required int id,
    required DateTime at,
    required String title,
    required String body,
  }) async {
    await _ensureInitialized();
    await _plugin.zonedSchedule(
      id: id,
      scheduledDate: tz.TZDateTime.from(at.toUtc(), tz.UTC),
      notificationDetails: _details,
      androidScheduleMode: AndroidScheduleMode.inexactAllowWhileIdle,
      title: title,
      body: body,
    );
  }

  @override
  Future<void> cancel(int id) async {
    await _ensureInitialized();
    await _plugin.cancel(id: id);
  }

  Future<List<int>> pendingIds() async {
    await _ensureInitialized();
    final pending = await _plugin.pendingNotificationRequests();
    return [for (final request in pending) request.id];
  }
}

final notificationGatewayProvider = Provider<NotificationGateway>(
  (ref) => LocalNotificationGateway(),
);
