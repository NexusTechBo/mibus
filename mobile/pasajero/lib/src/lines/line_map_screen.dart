import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/format.dart';
import '../app/routes.dart';
import '../app/widgets.dart';
import '../location/geo.dart';
import '../location/location_providers.dart';
import '../map/bus_map_view.dart';
import '../map/map_attribution.dart';
import '../map/map_config.dart';
import 'line_detail_provider.dart';
import 'line_route_provider.dart';
import 'live_line_provider.dart';

typedef LineMapShape = ({MapRoute route, MapFocus? focus});

final lineMapShapeProvider = Provider.autoDispose
    .family<LineMapShape?, LineKey>((ref, key) {
      final color = ref.watch(
        lineDetailProvider(key.lineId)
            .select((value) => value.value?.detail.color),
      );
      final routeId = ref.watch(
        lineRouteProvider(key).select((value) => value?.route.id),
      );
      if (routeId == null) return null;
      final route = ref.read(lineRouteProvider(key))!.route;
      final points = [
        for (final position in route.geometry.coordinates)
          ?geoJsonPosition(position),
      ];
      if (points.length < 2) return null;
      return (
        route: MapRoute(id: route.id, points: points, color: lineColor(color)),
        focus: MapFocus.fitting(points, revision: route.id.hashCode),
      );
    });

class LineMapScreen extends ConsumerWidget {
  const LineMapScreen({
    super.key,
    required this.lineId,
    required this.direction,
    this.config = BusMapConfig.cochabamba,
  });

  final String lineId;

  final Direction direction;

  final BusMapConfig config;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final key = (lineId: lineId, direction: direction);
    final detail = ref.watch(lineDetailProvider(lineId)).value;
    final live = ref.watch(liveLineProvider(key));
    final location = ref.watch(passengerLocationProvider);
    final route = ref.watch(lineRouteProvider(key))?.route;
    final shape = ref.watch(lineMapShapeProvider(key));
    final mapView = ref.watch(busMapViewProvider);
    final destination = route?.toName ?? detail?.destinationFor(direction);
    final title = detail == null
        ? direction.label
        : 'Línea ${detail.detail.code} · ${direction.label}';
    final staleCount = live.buses.where((view) => view.stale).length;

    return Scaffold(
      appBar: AppBar(
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(title),
            if (destination != null)
              Text(
                'Hacia $destination',
                style: Theme.of(context).textTheme.bodySmall,
              ),
          ],
        ),
      ),
      body: Stack(
        children: [
          Positioned.fill(
            child: mapView.build(
              key: const ValueKey('line-map'),
              config: config,
              buses: [
                for (final view in live.buses)
                  MapBus(
                    id: view.bus.busId,
                    position: (lat: view.bus.lat, lng: view.bus.lng),
                    label: view.bus.internalNumber,
                    stale: view.stale,
                  ),
              ],
              userLocation: location is LocationFix ? location.point : null,
              route: shape?.route,
              focus: shape?.focus,
            ),
          ),
          Positioned(
            left: 12,
            right: 12,
            top: 12,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (!live.connected)
                  const NoticeBanner(
                    key: ValueKey('map-reconnecting'),
                    text: 'Reconectando…',
                    icon: Icons.sync,
                  )
                else if (live.hasSnapshot && live.buses.isEmpty)
                  const NoticeBanner(
                    key: ValueKey('map-no-buses'),
                    text: 'No hay buses en servicio en este sentido.',
                  )
                else if (staleCount > 0)
                  NoticeBanner(
                    key: const ValueKey('map-stale'),
                    text: staleCount == 1
                        ? 'Un bus no se actualiza desde ${_oldest(live)}: se muestra en gris.'
                        : '$staleCount buses no se actualizan: se muestran en gris.',
                    tone: NoticeTone.warning,
                  ),
              ],
            ),
          ),
          Positioned(
            left: 8,
            bottom: 6,
            child: SafeArea(
              child: MapAttribution(
                text: config.attribution,
                onTap: () => unawaited(context.push(AppRoutes.about)),
              ),
            ),
          ),
        ],
      ),
    );
  }

  String _oldest(LiveLineView live) {
    var oldest = Duration.zero;
    for (final view in live.buses) {
      if (view.stale && view.sinceUpdate > oldest) oldest = view.sinceUpdate;
    }
    return formatAgo(oldest);
  }
}
