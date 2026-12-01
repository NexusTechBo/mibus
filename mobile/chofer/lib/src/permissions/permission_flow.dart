import 'permission_gateway.dart';

enum PermissionStep {
  location(
    title: 'Ubicación',
    explanation:
        'MiBus necesita tu ubicación para mostrar a los pasajeros dónde '
        'está el bus. Solo se comparte mientras el turno está activo.',
    required: true,
  ),

  notifications(
    title: 'Notificaciones',
    explanation:
        'Mientras compartes tu ubicación verás un aviso fijo con la última '
        'posición enviada. Así sabes que MiBus está funcionando.',
    required: false,
  ),

  backgroundLocation(
    title: 'Ubicación todo el tiempo (opcional)',
    explanation:
        'Si el teléfono cierra MiBus para ahorrar memoria, este permiso '
        'deja que vuelva a enviar tu ubicación sin abrir la app. En la '
        'siguiente pantalla elige «Permitir todo el tiempo». Puedes '
        'omitirlo.',
    required: false,
  ),

  batteryOptimization(
    title: 'Batería',
    explanation:
        'Algunos teléfonos detienen las apps en segundo plano para ahorrar '
        'batería. Permite que MiBus no se optimice para que la ubicación '
        'se siga enviando con la pantalla apagada.',
    required: false,
  );

  const PermissionStep({
    required this.title,
    required this.explanation,
    required this.required,
  });

  final String title;

  final String explanation;

  final bool required;
}

final class PermissionSummary {
  const PermissionSummary({
    required this.location,
    required this.locationServiceEnabled,
    required this.notifications,
    required this.ignoringBatteryOptimizations,
  });

  final LocationAccess location;

  final bool locationServiceEnabled;

  final bool notifications;

  final bool ignoringBatteryOptimizations;

  bool get canTrack => location.allowsTracking && locationServiceEnabled;

  String? get blockingReason {
    if (!location.allowsTracking) {
      return location == LocationAccess.deniedForever
          ? 'La ubicación está denegada. Actívala en los ajustes de la app.'
          : 'MiBus necesita permiso de ubicación para iniciar.';
    }
    if (!locationServiceEnabled) {
      return 'El GPS del teléfono está apagado. Enciéndelo para iniciar.';
    }
    return null;
  }
}

typedef ExplainStep = Future<bool> Function(PermissionStep step);

final class PermissionFlow {
  PermissionFlow(this._gateway);

  final PermissionGateway _gateway;
  final Set<PermissionStep> _offered = {};

  Future<PermissionSummary> check() async => PermissionSummary(
    location: await _gateway.locationAccess(),
    locationServiceEnabled: await _gateway.isLocationServiceEnabled(),
    notifications: await _gateway.notificationsGranted(),
    ignoringBatteryOptimizations: await _gateway
        .isIgnoringBatteryOptimizations(),
  );

  Future<PermissionSummary> run(ExplainStep explain) async {
    var location = await _gateway.locationAccess();
    if (!location.allowsTracking) {
      if (location == LocationAccess.deniedForever) {
        if (await explain(PermissionStep.location)) {
          await _gateway.openAppSettings();
        }
        return check();
      }
      if (!await explain(PermissionStep.location)) return check();
      location = await _gateway.requestLocation();
      if (!location.allowsTracking) return check();
    }

    if (!await _gateway.notificationsGranted() &&
        await _offer(PermissionStep.notifications, explain)) {
      await _gateway.requestNotifications();
    }

    if (location == LocationAccess.whileInUse &&
        await _offer(PermissionStep.backgroundLocation, explain)) {
      await _gateway.requestLocation();
    }

    if (!await _gateway.isIgnoringBatteryOptimizations() &&
        await _offer(PermissionStep.batteryOptimization, explain)) {
      await _gateway.requestIgnoreBatteryOptimizations();
    }

    return check();
  }

  Future<bool> _offer(PermissionStep step, ExplainStep explain) async {
    if (!_offered.add(step)) return false;
    return explain(step);
  }
}
