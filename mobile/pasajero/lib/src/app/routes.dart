import 'package:mibus_core/mibus_core.dart';

abstract final class AppRoutes {
  static const String map = '/mapa';
  static const String lines = '/lineas';
  static const String fares = '/tarifas';
  static const String lineDetailPattern = '/linea/:id';
  static const String lineMapPattern = '/linea/:id/mapa';
  static const String about = '/acerca';
  static const String fareLineParameter = 'linea';

  static String faresFor(String lineId) =>
      '$fares?$fareLineParameter=${Uri.encodeQueryComponent(lineId)}';

  static String lineDetailPath(String lineId) => '/linea/$lineId';

  static String lineMapPath(String lineId) => '/linea/$lineId/mapa';

  static String lineDetail(String lineId, Direction direction) =>
      '${lineDetailPath(lineId)}?dir=${direction.wireName}';

  static String lineMap(String lineId, Direction direction) =>
      '${lineMapPath(lineId)}?dir=${direction.wireName}';

  static bool showsLine(String path, String lineId) =>
      path == lineDetailPath(lineId) || path == lineMapPath(lineId);
}

Direction directionFromQuery(String? value) =>
    value == Direction.inbound.wireName
    ? Direction.inbound
    : Direction.outbound;
