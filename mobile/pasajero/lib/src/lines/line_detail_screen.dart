import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../alerts/alert_sheet.dart';
import '../alerts/arrival_alert_monitor.dart';
import '../alerts/arrival_alert_store.dart';
import '../alerts/notification_gateway.dart';
import '../api/public_api.dart';
import '../app/format.dart';
import '../app/routes.dart';
import '../app/widgets.dart';
import '../favorites/favorites.dart';
import '../location/location_providers.dart';
import 'line_detail_provider.dart';
import 'line_list_tile.dart';
import 'line_route_provider.dart';
import 'line_eta_provider.dart';
import 'live_line_provider.dart';
import 'next_arrivals_provider.dart';
import 'route_strip.dart';

class LineDetailScreen extends ConsumerStatefulWidget {
  const LineDetailScreen({
    super.key,
    required this.lineId,
    this.initialDirection = Direction.outbound,
  });

  final String lineId;

  final Direction initialDirection;

  @override
  ConsumerState<LineDetailScreen> createState() => _LineDetailScreenState();
}

class _LineDetailScreenState extends ConsumerState<LineDetailScreen> {
  late Direction _direction = widget.initialDirection;

  LineKey get _key => (lineId: widget.lineId, direction: _direction);

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      ref.read(lastViewedLineProvider.notifier).remember(widget.lineId);
      ref.listenManual(lineDetailProvider(widget.lineId), (_, next) {
        final line = next.value?.detail;
        if (line == null) return;
        ref
            .read(favoritesProvider.notifier)
            .refreshLine(favoriteFromDetail(line));
      }, fireImmediately: true);
    });
  }

  Future<void> _refresh() async {
    ref.invalidate(lineDetailProvider(widget.lineId));
    ref.read(lineEtaProvider(_key).notifier).refresh();
    try {
      await ref.read(lineEtaProvider(_key).future);
    } on Exception {
      return;
    }
  }

  @override
  Widget build(BuildContext context) {
    final detail = ref.watch(lineDetailProvider(widget.lineId));
    ref.listen(liveLineProvider(_key).select((view) => view.connected), (
      previous,
      connected,
    ) {
      if (previous != false || !connected) return;
      final current = ref.read(lineDetailProvider(widget.lineId)).value;
      if (current?.offlineSince != null) {
        ref.invalidate(lineDetailProvider(widget.lineId));
      }
    });
    final live = ref.watch(liveLineProvider(_key));
    final arrivals = ref.watch(nextArrivalsProvider(_key));
    final origin = ref.watch(searchOriginProvider);
    final data = detail.value;

    return Scaffold(
      backgroundColor: MiBusColors.background,
      body: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          _Header(
            data: data,
            direction: _direction,
            busesInService: live.hasSnapshot ? live.buses.length : null,
            onDirection: (direction) => setState(() => _direction = direction),
            onMap: () => unawaited(
              context.push(AppRoutes.lineMap(widget.lineId, _direction)),
            ),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: _refresh,
              child: ListView(
                key: const ValueKey('line-detail-list'),
                padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
                children: [
                  if (detail.hasError && data == null)
                    _detailError(detail.error!)
                  else ...[
                    if (data?.offlineSince case final since?)
                      _Spaced(
                        NoticeBanner(
                          key: const ValueKey('detail-offline'),
                          text:
                              'Sin conexión · datos de ${formatAgo(ref.read(wallClockProvider)().toUtc().difference(since))}',
                          tone: NoticeTone.warning,
                          icon: Icons.cloud_off,
                        ),
                      ),
                    if (live.joinFailed && live.connected)
                      const _Spaced(
                        NoticeBanner(
                          key: ValueKey('join-failed'),
                          text: 'No se pudo cargar la ubicación de los buses. Reintentando…',
                          tone: NoticeTone.warning,
                          icon: Icons.sync_problem,
                        ),
                      ),
                    if (!live.connected)
                      _Spaced(
                        NoticeBanner(
                          key: const ValueKey('reconnecting'),
                          text:
                              live.status == LiveFeedStatus.connecting &&
                                  live.connectionEpoch == 0
                              ? 'Conectando…'
                              : 'Reconectando…',
                          icon: Icons.sync,
                        ),
                      ),
                    Row(
                      crossAxisAlignment: CrossAxisAlignment.baseline,
                      textBaseline: TextBaseline.alphabetic,
                      children: [
                        const Expanded(
                          child: _SectionTitle('Próximos hacia ti'),
                        ),
                        if (origin != null)
                          Text(
                            origin.source == OriginSource.picked
                                ? 'desde el punto elegido'
                                : 'desde tu ubicación',
                            style: const TextStyle(
                              fontSize: 13,
                              color: MiBusColors.muted,
                            ),
                          ),
                      ],
                    ),
                    const SizedBox(height: 12),
                    ..._arrivals(arrivals),
                    const SizedBox(height: 4),
                    _AlertControls(
                      lineKey: _key,
                      data: data,
                      arrivals: arrivals,
                    ),
                    const SizedBox(height: 20),
                    const _SectionTitle('Recorrido'),
                    const SizedBox(height: 12),
                    if (data == null)
                      const Center(child: CircularProgressIndicator())
                    else
                      RouteStrip(
                        route: ref.watch(lineRouteProvider(_key))?.route,
                        passengerProgressM: arrivals.passengerProgressM,
                        buses: live.buses,
                      ),
                    const SizedBox(height: 12),
                    const Text(
                      'Sin paradas fijas: puedes subir en cualquier punto del recorrido.',
                      style: TextStyle(fontSize: 12, color: MiBusColors.muted),
                    ),
                  ],
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }

  Widget _detailError(Object error) => NoticeBanner(
    key: const ValueKey('detail-error'),
    text: isNotFound(error)
        ? 'Esta línea no está disponible.'
        : isOffline(error)
        ? 'Sin conexión. Desliza hacia abajo para reintentar.'
        : 'No se pudo cargar la línea. Desliza hacia abajo para reintentar.',
    tone: NoticeTone.danger,
    icon: Icons.error_outline,
  );

  List<Widget> _arrivals(NextArrivals arrivals) {
    Widget message(
      String key,
      String text, {
      NoticeTone tone = NoticeTone.info,
    }) => _Spaced(NoticeBanner(key: ValueKey(key), text: text, tone: tone));
    return switch (arrivals.status) {
      ArrivalsStatus.loading => const [
        Padding(
          padding: EdgeInsets.all(16),
          child: Center(child: CircularProgressIndicator()),
        ),
      ],
      ArrivalsStatus.noOrigin => [
        message(
          'eta-no-origin',
          'Activa tu ubicación o elige un punto en el mapa para ver cuánto falta.',
        ),
      ],
      ArrivalsStatus.unavailable => [
        message(
          'eta-unavailable',
          'Los tiempos de llegada no están disponibles por ahora.',
          tone: NoticeTone.warning,
        ),
      ],
      ArrivalsStatus.error => [
        message(
          'eta-error',
          'No se pudieron calcular los tiempos de llegada. Desliza hacia abajo para reintentar.',
          tone: NoticeTone.warning,
        ),
      ],
      ArrivalsStatus.ready => [
        if (arrivals.farFromRoute)
          message(
            'far-from-route',
            arrivals.distanceToRouteM == null
                ? 'Estás lejos de esta ruta: los tiempos son aproximados.'
                : 'Estás ${formatDistanceAway(arrivals.distanceToRouteM!)} de esta ruta: los tiempos son aproximados.',
            tone: NoticeTone.warning,
          ),
        if (arrivals.items.isEmpty)
          message(
            'no-buses',
            'No hay buses en camino hacia ti en este sentido.',
          ),
        for (final item in arrivals.items) _Spaced(ArrivalCard(item: item)),
      ],
    };
  }
}

class _AlertControls extends ConsumerWidget {
  const _AlertControls({
    required this.lineKey,
    required this.data,
    required this.arrivals,
  });

  final LineKey lineKey;

  final LineDetailData? data;

  final NextArrivals arrivals;

  Future<void> _start(BuildContext context, WidgetRef ref) async {
    final detail = data?.detail;
    if (detail == null) return;
    final messenger = ScaffoldMessenger.of(context);
    final minutes = ref.read(arrivalAlertPolicyProvider).thresholdMinutes;
    final result = await ref
        .read(arrivalAlertProvider.notifier)
        .start(
          lineId: lineKey.lineId,
          direction: lineKey.direction,
          lineCode: detail.code,
          destination: data?.destinationFor(lineKey.direction),
          current: arrivalCandidates(arrivals),
        );
    final text = switch (result) {
      AlertStartResult.permissionDenied => notificationsOffText,
      AlertStartResult.channelDisabled => alertChannelOffText,
      AlertStartResult.replaced =>
        'Listo. Reemplazamos tu aviso anterior: solo puede haber uno a la vez.',
      AlertStartResult.started =>
        'Listo. Te avisaremos cuando falten $minutes min.',
    };
    final blocked =
        result == AlertStartResult.permissionDenied ||
        result == AlertStartResult.channelDisabled;
    final gateway = ref.read(notificationGatewayProvider);
    messenger.showSnackBar(
      SnackBar(
        content: Text(text),
        duration: blocked
            ? const Duration(seconds: 8)
            : const Duration(seconds: 4),
        action: blocked
            ? SnackBarAction(
                key: const ValueKey('alert-open-settings'),
                label: 'Abrir ajustes',
                onPressed: () => unawaited(gateway.openSettings()),
              )
            : null,
      ),
    );
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final active = ref.watch(
      arrivalAlertProvider.select((alert) => alert?.key == lineKey),
    );
    final hasBus = active && ref.watch(arrivalAlertHasBusProvider);
    final minutes = ref.watch(arrivalAlertPolicyProvider).thresholdMinutes;
    final shape = RoundedRectangleBorder(
      borderRadius: BorderRadius.circular(14),
    );
    if (active) {
      return Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          NoticeBanner(
            key: const ValueKey('alert-active'),
            icon: Icons.notifications_active,
            text:
                'Te avisaremos cuando el próximo bus esté a $minutes min. '
                '${alertTrackingText(hasBus: hasBus)}',
          ),
          const SizedBox(height: 8),
          OutlinedButton.icon(
            key: const ValueKey('notify-cancel'),
            onPressed: () =>
                unawaited(ref.read(arrivalAlertProvider.notifier).cancel()),
            style: OutlinedButton.styleFrom(
              minimumSize: const Size.fromHeight(52),
              shape: shape,
            ),
            icon: const Icon(Icons.notifications_off_outlined),
            label: const Text('Cancelar aviso'),
          ),
        ],
      );
    }
    final enabled = data != null && arrivals.status == ArrivalsStatus.ready;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        OutlinedButton.icon(
          key: const ValueKey('notify-me'),
          onPressed: enabled ? () => unawaited(_start(context, ref)) : null,
          style: OutlinedButton.styleFrom(
            minimumSize: const Size.fromHeight(52),
            shape: shape,
          ),
          icon: const Icon(Icons.notifications_none),
          label: Text('Avisarme cuando falten $minutes min'),
        ),
        const SizedBox(height: 6),
        const Text(
          preciseAlertText,
          style: TextStyle(fontSize: 12, color: MiBusColors.muted),
        ),
      ],
    );
  }
}

class _Spaced extends StatelessWidget {
  const _Spaced(this.child);

  final Widget child;

  @override
  Widget build(BuildContext context) =>
      Padding(padding: const EdgeInsets.only(bottom: 10), child: child);
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);

  final String text;

  @override
  Widget build(BuildContext context) {
    return Text(
      text,
      style: TextStyle(
        fontFamily: MiBusTypography.titleFontFamily,
        fontWeight: FontWeight.w700,
        fontSize: 18,
        color: MiBusColors.ink,
      ),
    );
  }
}

class _Header extends StatelessWidget {
  const _Header({
    required this.data,
    required this.direction,
    required this.busesInService,
    required this.onDirection,
    required this.onMap,
  });

  final LineDetailData? data;

  final Direction direction;

  final int? busesInService;

  final ValueChanged<Direction> onDirection;

  final VoidCallback onMap;

  @override
  Widget build(BuildContext context) {
    final detail = data?.detail;
    final color = lineColor(detail?.color);
    final subtitle = [
      ?detail?.name,
      if (busesInService case final count?)
        count == 1 ? '1 bus en ruta' : '$count buses en ruta',
    ].join(' · ');
    return ColoredBox(
      color: MiBusColors.primary,
      child: SafeArea(
        bottom: false,
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 18),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  _HeaderButton(
                    tooltip: 'Volver',
                    icon: Icons.arrow_back,
                    onPressed: () => Navigator.of(context).maybePop(),
                  ),
                  const SizedBox(width: 12),
                  LineBadge(
                    code: detail?.code ?? '',
                    color: color,
                    size: 48,
                    inverted: true,
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          detail == null ? 'Línea' : 'Línea ${detail.code}',
                          style: TextStyle(
                            fontFamily: MiBusTypography.titleFontFamily,
                            fontWeight: FontWeight.w700,
                            fontSize: 19,
                            color: Colors.white,
                          ),
                        ),
                        if (subtitle.isNotEmpty)
                          Text(
                            subtitle,
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                            style: const TextStyle(
                              fontSize: 13,
                              color: Color(0xFFCFE8DF),
                            ),
                          ),
                      ],
                    ),
                  ),
                  if (detail != null) ...[
                    const SizedBox(width: 4),
                    FavoriteLineButton(
                      line: favoriteFromDetail(detail),
                      color: Colors.white,
                    ),
                  ],
                  const SizedBox(width: 4),
                  _HeaderButton(
                    key: const ValueKey('open-line-map'),
                    tooltip: 'Ver en el mapa',
                    icon: Icons.map_outlined,
                    onPressed: onMap,
                  ),
                ],
              ),
              const SizedBox(height: 16),
              DirectionSelector(
                direction: direction,
                outboundLabel: _label(Direction.outbound),
                inboundLabel: _label(Direction.inbound),
                onChanged: onDirection,
              ),
            ],
          ),
        ),
      ),
    );
  }

  String _label(Direction value) {
    final destination = data?.destinationFor(value);
    return destination == null
        ? value.label
        : '${value.label} · a $destination';
  }
}

class _HeaderButton extends StatelessWidget {
  const _HeaderButton({
    super.key,
    required this.tooltip,
    required this.icon,
    required this.onPressed,
  });

  final String tooltip;

  final IconData icon;

  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: Colors.white.withValues(alpha: 0.14),
      borderRadius: BorderRadius.circular(12),
      child: IconButton(
        tooltip: tooltip,
        constraints: const BoxConstraints(minWidth: 44, minHeight: 44),
        onPressed: onPressed,
        icon: Icon(icon, color: Colors.white),
      ),
    );
  }
}

class DirectionSelector extends StatelessWidget {
  const DirectionSelector({
    super.key,
    required this.direction,
    required this.outboundLabel,
    required this.inboundLabel,
    required this.onChanged,
  });

  final Direction direction;

  final String outboundLabel;

  final String inboundLabel;

  final ValueChanged<Direction> onChanged;

  @override
  Widget build(BuildContext context) {
    Widget option(Direction value, String label) {
      final selected = value == direction;
      return Expanded(
        child: Semantics(
          button: true,
          selected: selected,
          child: Material(
            color: selected ? Colors.white : Colors.transparent,
            borderRadius: BorderRadius.circular(9),
            child: InkWell(
              key: ValueKey('direction-${value.wireName}'),
              borderRadius: BorderRadius.circular(9),
              onTap: selected ? null : () => onChanged(value),
              child: Container(
                height: 44,
                alignment: Alignment.center,
                padding: const EdgeInsets.symmetric(horizontal: 6),
                child: Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 14,
                    fontWeight: selected ? FontWeight.w600 : FontWeight.w500,
                    color: selected ? MiBusColors.primary : Colors.white,
                  ),
                ),
              ),
            ),
          ),
        ),
      );
    }

    return DecoratedBox(
      decoration: BoxDecoration(
        color: Colors.black.withValues(alpha: 0.18),
        borderRadius: BorderRadius.circular(12),
      ),
      child: Padding(
        padding: const EdgeInsets.all(4),
        child: Row(
          children: [
            option(Direction.outbound, outboundLabel),
            const SizedBox(width: 4),
            option(Direction.inbound, inboundLabel),
          ],
        ),
      ),
    );
  }
}

class ArrivalCard extends StatelessWidget {
  const ArrivalCard({super.key, required this.item});

  final ArrivalItem item;

  @override
  Widget build(BuildContext context) {
    final passing = item.passed && !item.isHere;
    final minutes = item.isHere
        ? 'Aquí'
        : passing
        ? 'Pasó'
        : item.etaSeconds <= arrivingSeconds
        ? '<1'
        : '${etaMinutes(item.etaSeconds)}';
    final status = item.isHere
        ? 'Está aquí'
        : passing
        ? 'Pasando · hace ${formatDistance(item.distanceM)}'
        : null;
    final details = [
      ?status,
      ?item.plate,
      if (status == null) formatDistance(item.distanceM),
      if (item.stale && item.sinceUpdate != null) formatAgo(item.sinceUpdate!),
      if (item.approximate) 'aprox.',
    ].join(' · ');
    final muted = item.stale || passing;
    final ink = muted ? MiBusColors.muted : MiBusColors.ink;
    final semantics = [
      status ??
          (item.etaSeconds <= arrivingSeconds
              ? 'Llegando'
              : '${etaMinutes(item.etaSeconds)} min'),
      item.internalNumber == null ? 'Bus' : 'Interno ${item.internalNumber}',
      details,
      'ocupación ${item.occupancy?.label ?? 'sin dato'}',
    ].join(', ');
    return Semantics(
      label: semantics,
      excludeSemantics: true,
      child: Container(
        key: ValueKey('arrival-${item.busId}'),
        padding: const EdgeInsets.all(14),
        decoration: BoxDecoration(
          color: muted ? MiBusColors.divider : MiBusColors.surface,
          border: Border.all(color: MiBusColors.border),
          borderRadius: BorderRadius.circular(16),
        ),
        child: Row(
          children: [
            SizedBox(
              width: 64,
              child: Column(
                children: [
                  Text(
                    minutes,
                    style: TextStyle(
                      fontFamily: MiBusTypography.titleFontFamily,
                      fontWeight: FontWeight.w700,
                      fontSize: status == null ? 26 : 18,
                      height: 1,
                      color: ink,
                    ),
                  ),
                  if (status == null)
                    const Text(
                      'min',
                      style: TextStyle(fontSize: 12, color: MiBusColors.muted),
                    ),
                ],
              ),
            ),
            const SizedBox(width: 14),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    item.internalNumber == null
                        ? 'Bus'
                        : 'Interno ${item.internalNumber}',
                    style: TextStyle(
                      fontWeight: FontWeight.w600,
                      fontSize: 15,
                      color: ink,
                    ),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    details,
                    style: const TextStyle(
                      fontSize: 13,
                      color: MiBusColors.muted,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(width: 8),
            OccupancyPill(occupancy: item.occupancy, muted: muted),
          ],
        ),
      ),
    );
  }
}
