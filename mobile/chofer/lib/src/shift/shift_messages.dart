import 'package:mibus_core/mibus_core.dart';

abstract final class ShiftProblemTypes {
  static const String busInShift = 'bus-in-shift';
  static const String driverInShift = 'driver-in-shift';
  static const String licenseExpired = 'license-expired';
  static const String driverUnavailable = 'driver-unavailable';
  static const String noPublishedRoute = 'no-published-route';
  static const String busUnavailable = 'bus-unavailable';
  static const String shiftClosed = 'shift-closed';
  static const String conflict = 'conflict';
}

abstract final class ShiftNotices {
  static const String shiftClosed =
      'Tu turno fue cerrado. Si no lo cerraste tú, habla con la central.';

  static const String endPending =
      'Terminaste el turno. Se confirmará con la central cuando vuelva la '
      'señal.';

  static const String alreadyInShift =
      'Ya tienes un turno abierto. Abriéndolo…';

  static const String offline =
      'Sin conexión con MiBus. Revisa tu señal e intenta de nuevo.';

  static const String resumed =
      'MiBus dejó de compartir tu ubicación y se reanudó. '
      'No uses «Forzar detención».';

  static const String trackingStartFailed =
      'No se pudo iniciar el envío de tu ubicación. Toca «Reintentar».';

  static const String previousStillEnding =
      'Todavía se está cerrando tu turno anterior. Espera un momento e '
      'intenta de nuevo.';

  static const String busStillInShift =
      'El bus sigue en turno con otro chofer. Intenta de nuevo.';

  static const String startInterrupted =
      'No se pudo confirmar el inicio del turno. Revisa tu turno en un '
      'momento.';

  static const String trackingStoppedWithError =
      'El envío de tu ubicación se detuvo por un error. Toca «Reintentar».';
}

String takeoverQuestion({String? internalNumber, String? driverName}) {
  final bus = internalNumber == null ? 'Ese bus' : 'El interno $internalNumber';
  final who = driverName ?? 'otro chofer';
  return '$bus está en turno con $who. ¿Tomar el bus? Su turno se cerrará.';
}

String shiftProblemMessage(ApiProblem problem) {
  if (problem.isNetworkError) return ShiftNotices.offline;
  return switch (problem.type) {
    ShiftProblemTypes.licenseExpired =>
      'Tu licencia está vencida. Habla con la central.',
    ShiftProblemTypes.driverUnavailable =>
      'Tu cuenta no está habilitada para iniciar turno. Habla con la central.',
    ShiftProblemTypes.noPublishedRoute =>
      'La línea no tiene recorrido publicado para ese sentido. '
          'Avisa a la central.',
    ShiftProblemTypes.busUnavailable =>
      'Ese bus no está disponible. Elige otro.',
    ShiftProblemTypes.busInShift => takeoverQuestion(
      internalNumber: problem.stringExtension('internalNumber'),
      driverName: problem.stringExtension('driverName'),
    ),
    ShiftProblemTypes.driverInShift => ShiftNotices.alreadyInShift,
    ShiftProblemTypes.shiftClosed => ShiftNotices.shiftClosed,
    ShiftProblemTypes.conflict =>
      'El turno cambió mientras lo actualizabas. Intenta de nuevo.',
    'too-many-requests' => 'Demasiados intentos. Espera un momento.',
    _ when (problem.status ?? 0) >= 500 =>
      'MiBus no responde ahora. Intenta de nuevo en un momento.',
    _ => 'No se pudo completar. Intenta de nuevo.',
  };
}
