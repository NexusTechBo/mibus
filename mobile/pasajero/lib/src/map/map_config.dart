import '../location/geo.dart';

const String openFreeMapPositronStyleUrl =
    'https://tiles.openfreemap.org/styles/positron';

const String mapStyleUrl = String.fromEnvironment(
  'MIBUS_MAP_STYLE_URL',
  defaultValue: openFreeMapPositronStyleUrl,
);

const String mapLabelFont = 'Noto Sans Bold';

const String openStreetMapAttribution = '© OpenStreetMap';

String mapAttributionFor(String styleUrl) =>
    styleUrl.startsWith('https://tiles.openfreemap.org/')
    ? 'OpenFreeMap © OpenMapTiles $openStreetMapAttribution'
    : openStreetMapAttribution;

const GeoPoint cochabambaCenter = (lat: -17.3935, lng: -66.1570);

const double cityZoom = 13;

const int mapTileCacheBytes = 30 * 1024 * 1024;

final class BusMapConfig {
  const BusMapConfig({
    required this.styleUrl,
    required this.center,
    required this.zoom,
  });

  static const BusMapConfig cochabamba = BusMapConfig(
    styleUrl: mapStyleUrl,
    center: cochabambaCenter,
    zoom: cityZoom,
  );

  final String styleUrl;

  final GeoPoint center;

  final double zoom;

  String get attribution => mapAttributionFor(styleUrl);
}
