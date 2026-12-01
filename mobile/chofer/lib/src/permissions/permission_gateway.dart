import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:geolocator/geolocator.dart';

/// The location access granted to the app.
enum LocationAccess {
  /// Not granted; the app may ask again.
  denied('Denegada'),

  /// Not granted and Android will not show the dialog again; only the app
  /// settings can change it.
  deniedForever('Denegada (abrir ajustes)'),

  /// Granted while the app is in use (enough for the foreground service).
  whileInUse('Mientras se usa la app'),

  /// Granted all the time.
  always('Todo el tiempo');

  const LocationAccess(this.label);

  /// The text shown in the UI (es-BO).
  final String label;

  /// Whether the foreground service may read the GPS.
  bool get allowsTracking => this == whileInUse || this == always;
}

/// The permission and system checks the driver app needs, behind an
/// interface so the flow can be tested without plugins.
abstract interface class PermissionGateway {
  /// The current location access.
  Future<LocationAccess> locationAccess();

  /// Asks for location access.
  ///
  /// When access is already "while in use", this asks for "all the time"
  /// (on Android 11+ the system opens the app's location settings).
  Future<LocationAccess> requestLocation();

  /// Whether the device GPS is on.
  Future<bool> isLocationServiceEnabled();

  /// Whether the app may show notifications.
  Future<bool> notificationsGranted();

  /// Asks for permission to show notifications (Android 13+).
  Future<bool> requestNotifications();

  /// Whether the app is excluded from battery optimization.
  Future<bool> isIgnoringBatteryOptimizations();

  /// Asks to exclude the app from battery optimization.
  Future<bool> requestIgnoreBatteryOptimizations();

  /// Opens the system settings of the app.
  Future<void> openAppSettings();
}

/// A [PermissionGateway] backed by `geolocator` and
/// `flutter_foreground_task`, which already ship the needed calls (no
/// `permission_handler`).
final class PluginPermissionGateway implements PermissionGateway {
  /// Creates the gateway.
  const PluginPermissionGateway();

  @override
  Future<LocationAccess> locationAccess() async =>
      _map(await Geolocator.checkPermission());

  @override
  Future<LocationAccess> requestLocation() async =>
      _map(await Geolocator.requestPermission());

  @override
  Future<bool> isLocationServiceEnabled() =>
      Geolocator.isLocationServiceEnabled();

  @override
  Future<bool> notificationsGranted() async =>
      await FlutterForegroundTask.checkNotificationPermission() ==
      NotificationPermission.granted;

  @override
  Future<bool> requestNotifications() async =>
      await FlutterForegroundTask.requestNotificationPermission() ==
      NotificationPermission.granted;

  @override
  Future<bool> isIgnoringBatteryOptimizations() =>
      FlutterForegroundTask.isIgnoringBatteryOptimizations;

  @override
  Future<bool> requestIgnoreBatteryOptimizations() =>
      FlutterForegroundTask.requestIgnoreBatteryOptimization();

  @override
  Future<void> openAppSettings() async {
    await Geolocator.openAppSettings();
  }

  static LocationAccess _map(LocationPermission permission) =>
      switch (permission) {
        LocationPermission.always => LocationAccess.always,
        LocationPermission.whileInUse => LocationAccess.whileInUse,
        LocationPermission.deniedForever => LocationAccess.deniedForever,
        LocationPermission.denied ||
        LocationPermission.unableToDetermine => LocationAccess.denied,
      };
}
