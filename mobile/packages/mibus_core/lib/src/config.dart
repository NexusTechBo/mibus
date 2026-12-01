library;

const String mibusApiUrl = String.fromEnvironment(
  'MIBUS_API_URL',
  defaultValue: 'http://10.0.2.2:5080',
);

final Uri mibusApiBaseUri = Uri.parse(mibusApiUrl);

Uri resolveApiUri(Uri baseUri, String path) {
  final basePath = baseUri.path.endsWith('/')
      ? baseUri.path.substring(0, baseUri.path.length - 1)
      : baseUri.path;
  final relative = path.startsWith('/') ? path : '/$path';
  return baseUri.replace(path: '$basePath$relative');
}
