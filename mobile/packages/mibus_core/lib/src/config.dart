/// Build-time configuration shared by the MiBus apps.
///
/// Values come from `--dart-define` so the same code runs against the
/// emulator, a phone on the LAN or a deployed backend without edits:
///
/// ```sh
/// flutter run --dart-define=MIBUS_API_URL=http://192.168.1.50:5080
/// ```
library;

/// The base URL of the MiBus backend, without a trailing slash.
///
/// Defaults to `http://10.0.2.2:5080`, the host's `localhost` as seen from
/// the Android emulator.
const String mibusApiUrl = String.fromEnvironment(
  'MIBUS_API_URL',
  defaultValue: 'http://10.0.2.2:5080',
);

/// The parsed form of [mibusApiUrl].
final Uri mibusApiBaseUri = Uri.parse(mibusApiUrl);

/// Resolves [path] (for example `/driver/positions`) against [baseUri].
///
/// Keeps any path prefix of [baseUri], so a backend served under
/// `https://host/api` still works.
Uri resolveApiUri(Uri baseUri, String path) {
  final basePath = baseUri.path.endsWith('/')
      ? baseUri.path.substring(0, baseUri.path.length - 1)
      : baseUri.path;
  final relative = path.startsWith('/') ? path : '/$path';
  return baseUri.replace(path: '$basePath$relative');
}
