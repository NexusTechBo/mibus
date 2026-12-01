/// Build-time configuration of the driver app for the Hito 1 proof of
/// concept.
///
/// The backend URL comes from `mibus_core` (`MIBUS_API_URL`). This file
/// only adds what is specific to the driver:
///
/// ```sh
/// flutter run --dart-define=MIBUS_TRANSPORT=signalr \
///   --dart-define=MIBUS_DEVICE_TOKEN=poc-bus-2
/// ```
library;

/// How the driver app sends its positions to the backend.
enum TransportKind {
  /// `POST /driver/positions` (option C of the proof of concept).
  http('HTTP'),

  /// `SendPositions` on the tracking hub (option A of the proof of concept).
  signalr('SignalR');

  const TransportKind(this.label);

  /// The text shown in the UI.
  final String label;

  /// Parses the value of `MIBUS_TRANSPORT`, or returns `null` if unknown.
  static TransportKind? tryParse(String value) {
    for (final kind in values) {
      if (kind.name == value.trim().toLowerCase()) return kind;
    }
    return null;
  }
}

/// The raw value of `--dart-define=MIBUS_TRANSPORT` (`http` or `signalr`).
const String transportSetting = String.fromEnvironment(
  'MIBUS_TRANSPORT',
  defaultValue: 'http',
);

/// The device token of the proof of concept (`poc-bus-1` or `poc-bus-2`).
///
/// The backend maps it to tenant, bus, line and direction; the app never
/// sends those in the payload.
const String deviceToken = String.fromEnvironment(
  'MIBUS_DEVICE_TOKEN',
  defaultValue: 'poc-bus-1',
);

/// The transport selected at build time, or `null` if the value is invalid.
final TransportKind? configuredTransport = TransportKind.tryParse(
  transportSetting,
);
