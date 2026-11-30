import 'permission_gateway.dart';

/// A step of the permission flow, in the order it runs.
enum PermissionStep {
  /// Location while the app is in use. Required.
  location(
    title: 'Ubicación',
    explanation:
        'MiBus necesita tu ubicación para mostrar a los pasajeros dónde '
        'está el bus. Solo se comparte mientras el turno está activo.',
    required: true,
  ),

  /// Notifications, to show the persistent tracking notice.
  notifications(
    title: 'Notificaciones',
    explanation:
        'Mientras compartes tu ubicación verás un aviso fijo con la última '
        'posición enviada. Así sabes que MiBus está funcionando.',
    required: false,
  ),

  /// Location all the time. Optional.
  backgroundLocation(
    title: 'Ubicación todo el tiempo (opcional)',
    explanation:
        'Si el teléfono cierra MiBus para ahorrar memoria, este permiso '
        'deja que vuelva a enviar tu ubicación sin abrir la app. En la '
        'siguiente pantalla elige «Permitir todo el tiempo». Puedes '
        'omitirlo.',
    required: false,
  ),

  /// Exclusion from battery optimization.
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

  /// The title of the explanation dialog (es-BO).
  final String title;

  /// The short explanation shown before asking (es-BO).
  final String explanation;

  /// Whether tracking cannot start without this step.
  final bool required;
}

/// The state of every permission after running the flow.
final class PermissionSummary {
  /// Creates a summary.
  const PermissionSummary({
    required this.location,
    required this.locationServiceEnabled,
    required this.notifications,
    required this.ignoringBatteryOptimizations,
  });

  /// The location access.
  final LocationAccess location;

  /// Whether the device GPS is on.
  final bool locationServiceEnabled;

  /// Whether notifications are allowed.
  final bool notifications;

  /// Whether the app is excluded from battery optimization.
  final bool ignoringBatteryOptimizations;

  /// Whether the tracking service can start.
  bool get canTrack => location.allowsTracking && locationServiceEnabled;

  /// Why tracking cannot start, or `null` if it can.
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

/// Shows the explanation of [step]; returns `true` if the driver accepts
/// to continue to the system dialog.
typedef ExplainStep = Future<bool> Function(PermissionStep step);

/// Asks for the driver app permissions one step at a time, explaining each
/// one first, in this order: location, notifications, location all the
/// time (optional) and battery optimization.
///
/// Steps already granted are skipped without explanation. Optional steps
/// are offered once per flow instance, so starting the service again does
/// not repeat them. If the required location step is refused, the flow
/// stops there.
final class PermissionFlow {
  /// Creates the flow over [gateway].
  PermissionFlow(this._gateway);

  final PermissionGateway _gateway;
  final Set<PermissionStep> _offered = {};

  /// Reads the current state without asking anything.
  Future<PermissionSummary> check() async => PermissionSummary(
    location: await _gateway.locationAccess(),
    locationServiceEnabled: await _gateway.isLocationServiceEnabled(),
    notifications: await _gateway.notificationsGranted(),
    ignoringBatteryOptimizations: await _gateway
        .isIgnoringBatteryOptimizations(),
  );

  /// Runs the flow and returns the resulting state.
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

  /// Explains an optional [step] the first time only.
  Future<bool> _offer(PermissionStep step, ExplainStep explain) async {
    if (!_offered.add(step)) return false;
    return explain(step);
  }
}
