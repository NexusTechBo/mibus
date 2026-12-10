import 'permission_gateway.dart';

enum PermissionStep {
  location(required: true),

  preciseLocation(required: true),

  notifications(required: false),

  batteryOptimization(required: false),

  manufacturerSettings(required: false),

  forceStopWarning(required: false);

  const PermissionStep({required this.required});

  final bool required;

  static const List<PermissionStep> onboardingOrder = [
    notifications,
    batteryOptimization,
    manufacturerSettings,
    forceStopWarning,
  ];
}

final class PermissionSummary {
  const PermissionSummary({
    required this.location,
    required this.preciseLocation,
    required this.locationServiceEnabled,
    required this.notifications,
    required this.ignoringBatteryOptimizations,
  });

  final LocationAccess location;

  final bool? preciseLocation;

  final bool locationServiceEnabled;

  final bool notifications;

  final bool ignoringBatteryOptimizations;

  bool get hasRequiredPermissions =>
      location.allowsTracking && preciseLocation != false;

  bool get canTrack => hasRequiredPermissions && locationServiceEnabled;

  String? get blockingReason {
    if (!location.allowsTracking) {
      return location == LocationAccess.deniedForever
          ? 'La ubicación está denegada. Actívala en los ajustes de la app.'
          : 'MiBus necesita permiso de ubicación para iniciar.';
    }
    if (preciseLocation == false) {
      return 'Activa la ubicación precisa: con la aproximada no se puede '
          'mostrar el bus.';
    }
    if (!locationServiceEnabled) {
      return 'El GPS del celular está apagado. Enciéndelo para iniciar.';
    }
    return null;
  }
}

final class PermissionFlow {
  const PermissionFlow(this._gateway);

  final PermissionGateway _gateway;

  Future<PermissionSummary> check() async {
    final [
      location as LocationAccess,
      precise as bool?,
      serviceEnabled as bool,
      notifications as bool,
      ignoringBattery as bool,
    ] = await Future.wait<Object?>([
      _gateway.locationAccess(),
      _preciseOrUnknown(),
      _gateway.isLocationServiceEnabled(),
      _gateway.notificationsGranted(),
      _gateway.isIgnoringBatteryOptimizations(),
    ]);
    return PermissionSummary(
      location: location,
      preciseLocation: location.allowsTracking ? precise : false,
      locationServiceEnabled: serviceEnabled,
      notifications: notifications,
      ignoringBatteryOptimizations: ignoringBattery,
    );
  }

  PermissionStep? nextStep(
    PermissionSummary summary, {
    required bool onboardingCompleted,
    Set<PermissionStep> handled = const {},
  }) {
    if (!summary.location.allowsTracking) return PermissionStep.location;
    if (summary.preciseLocation == false) {
      return PermissionStep.preciseLocation;
    }
    if (onboardingCompleted) return null;
    for (final step in PermissionStep.onboardingOrder) {
      if (handled.contains(step)) continue;
      final alreadyGranted = switch (step) {
        PermissionStep.notifications => summary.notifications,
        PermissionStep.batteryOptimization =>
          summary.ignoringBatteryOptimizations,
        _ => false,
      };
      if (!alreadyGranted) return step;
    }
    return null;
  }

  Future<PermissionSummary> perform(PermissionStep step) async {
    switch (step) {
      case PermissionStep.location:
        final access = await _gateway.locationAccess();
        if (access == LocationAccess.deniedForever) {
          await _gateway.openAppSettings();
        } else {
          await _gateway.requestLocation();
        }
      case PermissionStep.preciseLocation:
        final access = await _gateway.requestLocation();
        if (access.allowsTracking && await _preciseOrUnknown() == false) {
          await _gateway.openAppSettings();
        }
      case PermissionStep.notifications:
        await _gateway.requestNotifications();
      case PermissionStep.batteryOptimization:
        await _gateway.requestIgnoreBatteryOptimizations();
      case PermissionStep.manufacturerSettings:
        await _gateway.openAppSettings();
      case PermissionStep.forceStopWarning:
        break;
    }
    return check();
  }

  Future<bool?> _preciseOrUnknown() async {
    try {
      return await _gateway.isPreciseLocation();
    } on Exception {
      return null;
    }
  }
}
