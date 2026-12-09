import 'package:mibus_chofer/src/permissions/permission_gateway.dart';

final class FakePermissionGateway implements PermissionGateway {
  FakePermissionGateway({
    this.access = LocationAccess.whileInUse,
    this.precise = true,
    this.serviceEnabled = true,
    this.notifications = true,
    this.ignoringBattery = true,
  });

  LocationAccess access;
  bool precise;
  bool serviceEnabled;
  bool notifications;
  bool ignoringBattery;
  Exception? preciseError;
  Exception? serviceError;

  LocationAccess Function()? onRequestLocation;
  final List<String> calls = [];

  @override
  Future<LocationAccess> locationAccess() async => access;

  @override
  Future<LocationAccess> requestLocation() async {
    calls.add('requestLocation');
    if (onRequestLocation case final answer?) access = answer();
    return access;
  }

  @override
  Future<bool> isPreciseLocation() async {
    if (preciseError case final error?) throw error;
    return precise;
  }

  @override
  Future<bool> isLocationServiceEnabled() async {
    if (serviceError case final error?) throw error;
    return serviceEnabled;
  }

  @override
  Future<bool> notificationsGranted() async => notifications;

  @override
  Future<bool> requestNotifications() async {
    calls.add('requestNotifications');
    return notifications;
  }

  @override
  Future<bool> isIgnoringBatteryOptimizations() async => ignoringBattery;

  @override
  Future<bool> requestIgnoreBatteryOptimizations() async {
    calls.add('requestIgnoreBatteryOptimizations');
    return ignoringBattery;
  }

  @override
  Future<void> openAppSettings() async => calls.add('openAppSettings');
}
