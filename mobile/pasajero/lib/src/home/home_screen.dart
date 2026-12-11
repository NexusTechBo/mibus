import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

import '../api/public_api.dart';
import '../app/format.dart';
import '../app/routes.dart';
import '../app/widgets.dart';
import '../lines/live_line_provider.dart';
import '../lines/staleness_policy.dart';
import '../location/geo.dart';
import '../location/location_gateway.dart';
import '../location/location_providers.dart';
import '../map/bus_map_view.dart';
import '../map/map_attribution.dart';
import '../map/map_config.dart';
import 'arrivals_provider.dart';
import 'line_search_provider.dart';

class HomeScreen extends ConsumerStatefulWidget {
  const HomeScreen({super.key, this.config = BusMapConfig.cochabamba});

  final BusMapConfig config;

  @override
  ConsumerState<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends ConsumerState<HomeScreen> {
  final TextEditingController _searchText = TextEditingController();
  final FocusNode _searchFocus = FocusNode();
  MapFocus? _focus;
  int _focusRevision = 0;
  bool _centeredOnUser = false;
  GeoPoint? _cameraCenter;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      unawaited(ref.read(locationPermissionProvider.notifier).askOnce());
    });
  }

  @override
  void dispose() {
    _searchText.dispose();
    _searchFocus.dispose();
    super.dispose();
  }

  void _focusOn(GeoPoint point, {double zoom = 15}) {
    setState(
      () => _focus = MapFocus.point(
        point,
        zoom: zoom,
        revision: ++_focusRevision,
      ),
    );
  }

  void _openLine(String lineId, Direction direction) {
    _searchFocus.unfocus();
    unawaited(context.push(AppRoutes.lineDetail(lineId, direction)));
  }

  void _pick(GeoPoint point) {
    ref.read(pickedOriginProvider.notifier).pick(point);
  }

  void _useMyLocation() {
    ref.read(pickedOriginProvider.notifier).useMyLocation();
    final location = ref.read(passengerLocationProvider);
    if (location is LocationFix) {
      _focusOn(location.point);
      return;
    }
    final access = ref.read(locationPermissionProvider);
    final notifier = ref.read(locationPermissionProvider.notifier);
    if (access?.permission == LocationPermissionState.deniedForever) {
      unawaited(notifier.openSettings());
    } else {
      unawaited(notifier.request());
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen(searchOriginProvider, (_, origin) {
      if (_centeredOnUser || origin?.source != OriginSource.location) return;
      _centeredOnUser = true;
      _focusOn(origin!.point);
    });
    final location = ref.watch(passengerLocationProvider);
    final origin = ref.watch(arrivalsOriginProvider);
    final search = ref.watch(lineSearchProvider);
    final arrivalsKey = origin == null
        ? null
        : roundPoint(origin.point, nearbyCoordinateDecimals);
    final arrivals = arrivalsKey == null
        ? null
        : ref.watch(arrivalsProvider(arrivalsKey));
    ref.watch(lastArrivalsProvider);
    final waiting =
        arrivals != null && !arrivals.hasValue && !arrivals.hasError;
    final data =
        arrivals?.value ??
        (waiting
            ? ref.read(lastArrivalsProvider.notifier).near(arrivalsKey!)
            : null);
    final mapView = ref.watch(busMapViewProvider);
    final userPoint = location is LocationFix ? location.point : null;
    final showSearchHere = origin?.source != OriginSource.location;

    return Scaffold(
      resizeToAvoidBottomInset: false,
      body: Stack(
        children: [
          Positioned.fill(
            child: mapView.build(
              key: const ValueKey('bus-map'),
              config: widget.config,
              buses: [
                if (origin?.source == OriginSource.picked)
                  MapBus(
                    id: 'picked-origin',
                    position: origin!.point,
                    color: MiBusColors.primary,
                  ),
                ..._markers(data),
              ],
              userLocation: userPoint,
              focus: _focus,
              onLongPress: _pick,
              onCameraIdle: (center) => _cameraCenter = center,
            ),
          ),
          SafeArea(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 0),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  _SearchField(
                    controller: _searchText,
                    focusNode: _searchFocus,
                    onChanged: ref.read(lineSearchProvider.notifier).setQuery,
                    onClear: () {
                      _searchText.clear();
                      ref.read(lineSearchProvider.notifier).clear();
                    },
                    onMyLocation: _useMyLocation,
                  ),
                  const SizedBox(height: 8),
                  if (search.active)
                    Flexible(
                      child: _SearchResults(
                        state: search,
                        onOpen: (line) => _openLine(
                          line.id,
                          line.directions.isEmpty
                              ? Direction.outbound
                              : Direction.fromJson(
                                  line.directions.first.direction.value,
                                ),
                        ),
                      ),
                    )
                  else ...[
                    if (location is LocationFix && location.approximate)
                      const NoticeBanner(
                        key: ValueKey('approximate-notice'),
                        text: 'Activa la ubicación precisa para ver las líneas cerca de ti',
                        tone: NoticeTone.warning,
                        icon: Icons.location_searching,
                      ),
                    if (showSearchHere)
                      Align(
                        child: FilledButton.tonalIcon(
                          key: const ValueKey('search-here'),
                          onPressed: () =>
                              _pick(_cameraCenter ?? widget.config.center),
                          icon: const Icon(Icons.travel_explore),
                          label: const Text('Buscar en esta zona'),
                        ),
                      ),
                    const SizedBox(height: 4),
                    Align(
                      alignment: Alignment.centerLeft,
                      child: MapAttribution(text: widget.config.attribution),
                    ),
                  ],
                ],
              ),
            ),
          ),
          if (!search.active)
            _NearbySheet(
              origin: origin,
              location: location,
              arrivals: arrivals,
              data: data,
              onOpen: _openLine,
              onRefresh: arrivalsKey == null
                  ? null
                  : () => ref
                        .read(arrivalsProvider(arrivalsKey).notifier)
                        .refreshNow(),
              onUseLocation: _useMyLocation,
            ),
        ],
      ),
    );
  }

  List<MapBus> _markers(ArrivalsData? data) {
    if (data == null) return const [];
    final clock = ref.read(serverClockProvider);
    final policy = ref.read(stalenessPolicyProvider);
    return [
      for (final line in data.response.lines)
        if (bestDirection(line)?.nextBus case final next?)
          MapBus(
            id: line.lineId,
            position: (lat: next.lat.toDouble(), lng: next.lng.toDouble()),
            label: line.code,
            color: lineColor(line.color),
            stale:
                data.offline ||
                policy.classify(sinceUpdate: clock.ageOf(next.recordedAt)) !=
                    BusFreshness.fresh,
          ),
    ];
  }
}

api.PublicArrivalDirectionResponse? bestDirection(
  api.PublicArrivalLineResponse line,
) {
  api.PublicArrivalDirectionResponse? best;
  for (final direction in line.directions) {
    if (best == null) {
      best = direction;
      continue;
    }
    final next = direction.nextBus;
    final bestNext = best.nextBus;
    if (next != null &&
        (bestNext == null || next.etaSeconds < bestNext.etaSeconds)) {
      best = direction;
    } else if (next == null &&
        bestNext == null &&
        direction.distanceToRouteM < best.distanceToRouteM) {
      best = direction;
    }
  }
  return best;
}

class _SearchField extends StatelessWidget {
  const _SearchField({
    required this.controller,
    required this.focusNode,
    required this.onChanged,
    required this.onClear,
    required this.onMyLocation,
  });

  final TextEditingController controller;

  final FocusNode focusNode;

  final ValueChanged<String> onChanged;

  final VoidCallback onClear;

  final VoidCallback onMyLocation;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        Expanded(
          child: Material(
            color: MiBusColors.surface,
            borderRadius: BorderRadius.circular(14),
            elevation: 1,
            child: TextField(
              key: const ValueKey('line-search'),
              controller: controller,
              focusNode: focusNode,
              onChanged: onChanged,
              textInputAction: TextInputAction.search,
              decoration: InputDecoration(
                hintText: '¿A dónde vas?',
                prefixIcon: const Icon(
                  Icons.search,
                  color: MiBusColors.primary,
                ),
                suffixIcon: ListenableBuilder(
                  listenable: controller,
                  builder: (context, _) => controller.text.isEmpty
                      ? const SizedBox.shrink()
                      : IconButton(
                          tooltip: 'Borrar',
                          onPressed: onClear,
                          icon: const Icon(Icons.close),
                        ),
                ),
                filled: true,
                fillColor: MiBusColors.surface,
                contentPadding: const EdgeInsets.symmetric(vertical: 16),
                border: OutlineInputBorder(
                  borderRadius: BorderRadius.circular(14),
                  borderSide: const BorderSide(color: MiBusColors.border),
                ),
                enabledBorder: OutlineInputBorder(
                  borderRadius: BorderRadius.circular(14),
                  borderSide: const BorderSide(color: MiBusColors.border),
                ),
              ),
            ),
          ),
        ),
        const SizedBox(width: 8),
        Material(
          color: MiBusColors.surface,
          borderRadius: BorderRadius.circular(14),
          elevation: 1,
          child: IconButton(
            key: const ValueKey('my-location'),
            tooltip: 'Usar mi ubicación',
            constraints: const BoxConstraints(minWidth: 52, minHeight: 52),
            onPressed: onMyLocation,
            icon: const Icon(Icons.my_location, color: MiBusColors.primary),
          ),
        ),
      ],
    );
  }
}

class _SearchResults extends StatelessWidget {
  const _SearchResults({required this.state, required this.onOpen});

  final LineSearchState state;

  final ValueChanged<api.PublicLineSummaryResponse> onOpen;

  @override
  Widget build(BuildContext context) {
    final Widget content = switch (state.status) {
      LineSearchStatus.idle => const _SearchMessage(
        'Escribe al menos 2 letras: el número o nombre de la línea, o un lugar.',
      ),
      LineSearchStatus.searching when state.results.isEmpty => const Padding(
        padding: EdgeInsets.all(24),
        child: Center(child: CircularProgressIndicator()),
      ),
      LineSearchStatus.error => _SearchMessage(
        state.offline
            ? 'Sin conexión. Revisa tus datos móviles e intenta de nuevo.'
            : 'No se pudo buscar. Intenta de nuevo.',
      ),
      _ when state.results.isEmpty => const _SearchMessage(
        'No encontramos líneas con ese nombre o lugar.',
      ),
      _ => ListView.separated(
        shrinkWrap: true,
        padding: const EdgeInsets.symmetric(vertical: 8),
        itemCount: state.results.length,
        separatorBuilder: (_, _) => const Divider(height: 1),
        itemBuilder: (context, index) {
          final line = state.results[index];
          final destinations = [
            for (final direction in line.directions) ?direction.toName,
          ];
          return ListTile(
            key: ValueKey('search-result-${line.id}'),
            leading: LineBadge(
              code: line.code,
              color: lineColor(line.color),
              size: 44,
            ),
            title: Text(line.name),
            subtitle: destinations.isEmpty
                ? Text(line.centralName)
                : Text('Hacia ${destinations.join(' · ')}'),
            onTap: () => onOpen(line),
          );
        },
      ),
    };
    return Material(
      key: const ValueKey('search-results'),
      color: MiBusColors.surface,
      elevation: 2,
      borderRadius: BorderRadius.circular(16),
      clipBehavior: Clip.antiAlias,
      child: content,
    );
  }
}

class _SearchMessage extends StatelessWidget {
  const _SearchMessage(this.text);

  final String text;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(20),
      child: Text(text, style: Theme.of(context).textTheme.bodyMedium),
    );
  }
}

class _NearbySheet extends ConsumerWidget {
  const _NearbySheet({
    required this.origin,
    required this.location,
    required this.arrivals,
    required this.data,
    required this.onOpen,
    required this.onRefresh,
    required this.onUseLocation,
  });

  final SearchOrigin? origin;

  final PassengerLocation location;

  final AsyncValue<ArrivalsData>? arrivals;

  final ArrivalsData? data;

  final void Function(String lineId, Direction direction) onOpen;

  final Future<void> Function()? onRefresh;

  final VoidCallback onUseLocation;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final textTheme = Theme.of(context).textTheme;
    final now = ref.watch(wallClockProvider)();
    return DraggableScrollableSheet(
      key: const ValueKey('nearby-sheet'),
      initialChildSize: 0.45,
      minChildSize: 0.2,
      maxChildSize: 0.9,
      builder: (context, scrollController) {
        final children = <Widget>[
          Center(
            child: Container(
              width: 40,
              height: 4,
              margin: const EdgeInsets.only(top: 10, bottom: 12),
              decoration: BoxDecoration(
                color: MiBusColors.borderInput,
                borderRadius: BorderRadius.circular(2),
              ),
            ),
          ),
          Row(
            crossAxisAlignment: CrossAxisAlignment.baseline,
            textBaseline: TextBaseline.alphabetic,
            children: [
              Expanded(
                child: Text(
                  'Líneas cerca de ti',
                  style: textTheme.titleLarge?.copyWith(
                    fontFamily: MiBusTypography.titleFontFamily,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
              if (origin case final origin?)
                Text(
                  origin.source == OriginSource.picked
                      ? 'Punto elegido'
                      : 'Tu ubicación',
                  style: textTheme.bodySmall?.copyWith(
                    color: MiBusColors.muted,
                  ),
                ),
            ],
          ),
          const SizedBox(height: 10),
          ..._content(context, now),
        ];
        final list = ListView(
          controller: scrollController,
          padding: const EdgeInsets.fromLTRB(16, 0, 16, 24),
          children: children,
        );
        return Material(
          color: MiBusColors.surface,
          elevation: 8,
          borderRadius: const BorderRadius.vertical(top: Radius.circular(24)),
          clipBehavior: Clip.antiAlias,
          child: onRefresh == null
              ? list
              : RefreshIndicator(onRefresh: onRefresh!, child: list),
        );
      },
    );
  }

  List<Widget> _content(BuildContext context, DateTime now) {
    if (origin == null) return [_noOrigin(context)];
    final value = data;
    if (value == null) {
      if (arrivals?.hasError ?? false) {
        return [
          NoticeBanner(
            key: const ValueKey('arrivals-error'),
            text: isOffline(arrivals!.error!)
                ? 'Sin conexión. Desliza hacia abajo para reintentar.'
                : 'No se pudieron cargar las líneas cercanas. Desliza hacia abajo para reintentar.',
            tone: NoticeTone.danger,
            icon: Icons.cloud_off,
          ),
        ];
      }
      return const [
        Padding(
          padding: EdgeInsets.all(24),
          child: Center(child: CircularProgressIndicator()),
        ),
      ];
    }
    final response = value.response;
    final age = formatAgo(now.toUtc().difference(value.receivedAt));
    final refreshingCache =
        arrivals?.value == null && (arrivals?.isLoading ?? false);
    return [
      if (refreshingCache)
        Padding(
          padding: const EdgeInsets.only(bottom: 10),
          child: NoticeBanner(
            key: const ValueKey('refreshing-notice'),
            text: 'Actualizando · datos de $age',
            icon: Icons.sync,
          ),
        )
      else if (value.offline)
        Padding(
          padding: const EdgeInsets.only(bottom: 10),
          child: NoticeBanner(
            key: const ValueKey('offline-notice'),
            text: 'Sin conexión · datos de $age',
            tone: NoticeTone.warning,
            icon: Icons.cloud_off,
          ),
        ),
      if (!response.liveAvailable)
        const Padding(
          padding: EdgeInsets.only(bottom: 10),
          child: NoticeBanner(
            key: ValueKey('live-unavailable'),
            text: 'La ubicación de los buses no está disponible por ahora.',
            tone: NoticeTone.warning,
          ),
        ),
      if (response.lines.isEmpty)
        const Padding(
          padding: EdgeInsets.symmetric(vertical: 16),
          child: Text(
            'No hay líneas a menos de 800 m. Busca otra zona o una línea por su nombre.',
          ),
        ),
      for (final line in response.lines)
        if (bestDirection(line) case final direction?)
          Padding(
            padding: const EdgeInsets.only(bottom: 10),
            child: NearbyLineTile(
              line: line,
              direction: direction,
              liveAvailable: response.liveAvailable,
              offline: value.offline,
              onTap: () => onOpen(
                line.lineId,
                Direction.fromJson(direction.direction.value),
              ),
            ),
          ),
    ];
  }

  Widget _noOrigin(BuildContext context) {
    final location = this.location;
    final text = switch (location) {
      LocationDenied(serviceDisabled: true) =>
        'Enciende la ubicación del celular para ver las líneas cerca de ti.',
      LocationDenied() =>
        'Permite el acceso a tu ubicación para ver las líneas cerca de ti.',
      _ => 'Buscando tu ubicación…',
    };
    return Column(
      key: const ValueKey('no-origin'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(text, style: Theme.of(context).textTheme.bodyLarge),
        const SizedBox(height: 8),
        Text(
          'También puedes mantener presionado el mapa para elegir un punto, o tocar «Buscar en esta zona».',
          style: Theme.of(context).textTheme.bodySmall
              ?.copyWith(color: MiBusColors.muted),
        ),
        if (location is LocationDenied) ...[
          const SizedBox(height: 12),
          FilledButton.icon(
            key: const ValueKey('allow-location'),
            onPressed: onUseLocation,
            icon: const Icon(Icons.my_location),
            label: Text(
              location.permanently || location.serviceDisabled
                  ? 'Abrir ajustes'
                  : 'Permitir ubicación',
            ),
          ),
        ],
      ],
    );
  }
}

class NearbyLineTile extends StatelessWidget {
  const NearbyLineTile({
    super.key,
    required this.line,
    required this.direction,
    required this.liveAvailable,
    required this.onTap,
    this.offline = false,
  });

  final api.PublicArrivalLineResponse line;

  final api.PublicArrivalDirectionResponse direction;

  final bool liveAvailable;

  final VoidCallback onTap;

  final bool offline;

  @override
  Widget build(BuildContext context) {
    final next = direction.nextBus;
    final destination = direction.toName;
    final parts = [
      formatDistanceAway(direction.distanceToRouteM),
      if (destination != null) 'hacia $destination',
    ];
    final eta = offline
        ? '—'
        : next == null
        ? (liveAvailable ? 'Sin buses en camino' : null)
        : formatEta(next.etaSeconds);
    return Material(
      color: MiBusColors.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: const BorderSide(color: MiBusColors.border),
      ),
      child: InkWell(
        key: ValueKey('nearby-${line.lineId}'),
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Row(
            children: [
              LineBadge(code: line.code, color: lineColor(line.color)),
              const SizedBox(width: 14),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      line.name,
                      style: const TextStyle(
                        fontWeight: FontWeight.w600,
                        fontSize: 15,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text.rich(
                      TextSpan(
                        children: [
                          if (eta != null)
                            TextSpan(
                              text: '$eta · ',
                              style: const TextStyle(
                                fontWeight: FontWeight.w600,
                                color: MiBusColors.ink,
                              ),
                            ),
                          TextSpan(text: parts.join(' · ')),
                        ],
                      ),
                      style: const TextStyle(
                        fontSize: 13,
                        color: MiBusColors.muted,
                      ),
                    ),
                  ],
                ),
              ),
              if (next != null) ...[
                const SizedBox(width: 8),
                OccupancyPill(
                  occupancy: Occupancy.tryFromJson(next.occupancy?.toJson()),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}
