import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:geolocator/geolocator.dart';

enum LocationAccess {
  denied('Denegada'),

  deniedForever('Denegada (abrir ajustes)'),

  whileInUse('Mientras se usa la app'),

  always('Todo el tiempo');

  const LocationAccess(this.label);

  final String label;

  bool get allowsTracking => this == whileInUse || this == always;
}

abstract interface class PermissionGateway {
  Future<LocationAccess> locationAccess();

  Future<LocationAccess> requestLocation();

  Future<bool> isPreciseLocation();

  Future<bool> isLocationServiceEnabled();

  Future<bool> notificationsGranted();

  Future<bool> requestNotifications();

  Future<bool> isIgnoringBatteryOptimizations();

  Future<bool> requestIgnoreBatteryOptimizations();

  Future<void> openAppSettings();
}

final class PluginPermissionGateway implements PermissionGateway {
  const PluginPermissionGateway();

  @override
  Future<LocationAccess> locationAccess() async =>
      _map(await Geolocator.checkPermission());

  @override
  Future<LocationAccess> requestLocation() async =>
      _map(await Geolocator.requestPermission());

  @override
  Future<bool> isPreciseLocation() async =>
      await Geolocator.getLocationAccuracy() == LocationAccuracyStatus.precise;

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
