import 'package:flutter_foreground_task/flutter_foreground_task.dart';

import 'protocol.dart';

const String trackingNotificationTitle = 'MiBus está compartiendo tu ubicación';

const NotificationIcon trackingNotificationIcon = NotificationIcon(
  metaDataName: 'mibus.chofer.TRACKING_NOTIFICATION_ICON',
);

const String authLostNotificationText = 'Vuelve a iniciar sesión en MiBus';

const String startFailedNotificationText =
    'No se pudo iniciar MiBus. Abre la app para reintentar.';

String trackingNotificationText(TrackingStatus status) =>
    switch (status.state) {
      TrackingState.starting => 'Buscando señal de GPS…',
      TrackingState.sharing => switch (status.lastAccuracyM) {
        final double accuracy =>
          'Compartiendo ubicación · GPS ±${accuracy.round()} m',
        null => 'Compartiendo ubicación',
      },
      TrackingState.offline => 'Sin señal · ${_saved(status.pending)}',
      TrackingState.gpsOff => 'Enciende el GPS del celular',
      TrackingState.gpsWeak =>
        'Poca señal de GPS · revisa que la ubicación precisa esté activa',
      TrackingState.authLost => authLostNotificationText,
      TrackingState.shiftClosed => 'Tu turno terminó',
      TrackingState.stopping => 'Enviando las últimas posiciones…',
    };

String _saved(int pending) =>
    pending == 1 ? '1 posición guardada' : '$pending posiciones guardadas';
