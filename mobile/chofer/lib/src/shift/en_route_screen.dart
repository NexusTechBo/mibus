import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../app/providers.dart';
import '../app/routes.dart';
import '../app/theme.dart';
import '../app/widgets.dart';
import '../permissions/missing_permissions_banner.dart';
import '../permissions/permission_providers.dart';
import '../tracking/protocol.dart';
import '../tracking/tracking_controller.dart';
import '../tracking/tracking_notification.dart';
import 'assignment_provider.dart';
import 'shift_controller.dart';
import 'shift_format.dart';
import 'shift_messages.dart';

class EnRouteScreen extends ConsumerStatefulWidget {
  const EnRouteScreen({
    super.key,
    this.tickInterval = const Duration(seconds: 30),
  });

  final Duration tickInterval;

  @override
  ConsumerState<EnRouteScreen> createState() => _EnRouteScreenState();
}

class _EnRouteScreenState extends ConsumerState<EnRouteScreen> {
  late final Timer _ticker;
  bool _switching = false;

  @override
  void initState() {
    super.initState();
    _ticker = Timer.periodic(widget.tickInterval, (_) {
      if (mounted) setState(() {});
    });
    unawaited(
      Future.microtask(() {
        if (mounted) ref.read(trackingControllerProvider.notifier).refresh();
      }),
    );
  }

  @override
  void dispose() {
    _ticker.cancel();
    super.dispose();
  }

  Future<void> _end() async {
    final confirmed = await showConfirmDialog(
      context,
      title: '¿Terminar el turno?',
      message:
          'MiBus dejará de compartir tu ubicación y los pasajeros ya no verán '
          'este bus.',
      confirmLabel: 'Terminar turno',
      cancelLabel: 'Seguir en ruta',
      destructive: true,
    );
    if (!confirmed || !mounted) return;
    await ref.read(shiftControllerProvider.notifier).end();
  }

  Future<void> _switchDirection(DriverShiftResponse shift) async {
    final current = shift.currentTrip?.direction ?? Direction.inbound;
    final next = otherDirection(current);
    final destination = destinationOf(shift.routeEnds, current);
    final nextDestination = destinationOf(shift.routeEnds, next);
    final confirmed = await showConfirmDialog(
      context,
      title: destination == null
          ? '¿Llegaste al final del recorrido?'
          : '¿Llegaste a $destination?',
      message: nextDestination == null
          ? 'Se cerrará esta vuelta y empezará la ${directionName(next)}.'
          : 'Se cerrará esta vuelta y empezará la ${directionName(next)} '
                'hacia $nextDestination.',
      confirmLabel: 'Sí, iniciar ${directionName(next)}',
    );
    if (!confirmed || !mounted) return;
    setState(() => _switching = true);
    final error = await ref
        .read(shiftControllerProvider.notifier)
        .switchDirection();
    if (!mounted) return;
    setState(() => _switching = false);
    if (error != null) showMessage(context, error);
  }

  @override
  Widget build(BuildContext context) {
    final shiftState = ref.watch(shiftControllerProvider);
    final shift = shiftState.shift;
    if (shift == null) return const Scaffold();
    final tracking = ref.watch(trackingControllerProvider);
    final assignment = ref.watch(assignmentProvider).value;
    final seed = assignment?.activeShift?.id == shift.id ? assignment : null;
    final status = tracking.status;
    final neighbors = status != null ? status.neighbors : seed?.neighbors;
    final progress = status?.progress ?? seed?.progress;
    final now = ref.watch(clockProvider)();
    final elapsed = now.toUtc().difference(shift.startedAt.toUtc());
    final ending = shiftState.ending;
    final busy = ending || _switching;
    final permissions = ref.watch(permissionSummaryProvider).value;
    final missingPermissions =
        permissions != null && !permissions.hasRequiredPermissions;
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) ref.read(minimizeAppProvider)();
      },
      child: Scaffold(
        body: SafeArea(
          child: FillScrollView(
            padding: const EdgeInsets.fromLTRB(16, 16, 16, 18),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Row(
                  children: [
                    Expanded(
                      child: _StatusPill(
                        color: _statusColor(tracking),
                        text:
                            'En ruta · Int. ${shift.bus.internalNumber} · '
                            '${formatDurationHm(elapsed)}',
                      ),
                    ),
                    const SizedBox(width: 8),
                    OutlinedButton(
                      key: const ValueKey('end-shift'),
                      onPressed: busy ? null : _end,
                      style: OutlinedButton.styleFrom(
                        foregroundColor: MiBusColors.dangerText,
                        side: const BorderSide(color: MiBusColors.dangerBorder),
                        padding: const EdgeInsets.symmetric(horizontal: 16),
                        textStyle: const TextStyle(
                          fontSize: 17,
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                      child: ending
                          ? const SizedBox.square(
                              dimension: 24,
                              child: CircularProgressIndicator(strokeWidth: 3),
                            )
                          : const Text('Terminar'),
                    ),
                  ],
                ),
                if (ending) ...[
                  const SizedBox(height: 12),
                  const MessageBanner(
                    key: ValueKey('ending'),
                    message:
                        'Terminando el turno y enviando tus últimas '
                        'posiciones…',
                    tone: BannerTone.info,
                  ),
                ],
                if (tracking.resumed) ...[
                  const SizedBox(height: 12),
                  MessageBanner(
                    key: const ValueKey('tracking-resumed'),
                    message: ShiftNotices.resumed,
                    tone: BannerTone.info,
                    actionLabel: 'Entendido',
                    actionKey: const ValueKey('tracking-resumed-dismiss'),
                    onAction: () => ref
                        .read(trackingControllerProvider.notifier)
                        .dismissResumed(),
                  ),
                ],
                if (!ending &&
                    !tracking.running &&
                    !tracking.starting &&
                    tracking.startError != null) ...[
                  const SizedBox(height: 12),
                  MessageBanner(
                    key: const ValueKey('tracking-error'),
                    message: tracking.startError!,
                    actionLabel: 'Reintentar',
                    actionKey: const ValueKey('tracking-retry'),
                    onAction: () => ref
                        .read(trackingControllerProvider.notifier)
                        .ensureRunning(resumed: false),
                  ),
                ],
                if (!ending && missingPermissions) ...[
                  const SizedBox(height: 12),
                  const MissingPermissionsBanner(),
                ],
                const SizedBox(height: 14),
                _TripCard(shift: shift, progress: progress),
                const SizedBox(height: 14),
                IntrinsicHeight(
                  child: Row(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      Expanded(
                        child: _NeighborCard(
                          key: const ValueKey('neighbor-ahead'),
                          label: 'Bus delante',
                          value: neighborText(neighbors?.ahead),
                        ),
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: _NeighborCard(
                          key: const ValueKey('neighbor-behind'),
                          label: 'Bus detrás',
                          value: neighborText(neighbors?.behind),
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 14),
                Expanded(
                  child: _OccupancyPanel(
                    mark: shiftState.occupancy,
                    now: now,
                    enabled: !busy,
                    onPick: (level) => ref
                        .read(shiftControllerProvider.notifier)
                        .setOccupancy(level),
                  ),
                ),
                const SizedBox(height: 14),
                _SwitchDirectionButton(
                  shift: shift,
                  busy: _switching,
                  onPressed: busy ? null : () => _switchDirection(shift),
                ),
                const SizedBox(height: 8),
                _SharingIndicator(
                  tracking: tracking,
                  onOpenDiagnostics: () => context.push(AppRoutes.diagnostics),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

Color _statusColor(TrackingView tracking) {
  if (!tracking.running && !tracking.starting) return MiBusColors.dangerText;
  if (tracking.starting) return MiBusColors.muted;
  return switch (tracking.status?.state) {
    TrackingState.sharing => MiBusColors.success,
    TrackingState.offline || TrackingState.gpsWeak => MiBusColors.bus,
    TrackingState.gpsOff ||
    TrackingState.authLost ||
    TrackingState.shiftClosed => MiBusColors.dangerText,
    TrackingState.starting ||
    TrackingState.stopping ||
    null => MiBusColors.muted,
  };
}

class _StatusPill extends StatelessWidget {
  const _StatusPill({required this.text, required this.color});

  final String text;

  final Color color;

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const ValueKey('status-pill'),
      constraints: const BoxConstraints(minHeight: ChoferSizes.minTouch),
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
      decoration: BoxDecoration(
        color: MiBusColors.surface,
        border: Border.all(color: MiBusColors.border),
        borderRadius: BorderRadius.circular(12),
      ),
      child: Row(
        children: [
          Container(
            key: const ValueKey('status-dot'),
            width: 10,
            height: 10,
            decoration: BoxDecoration(color: color, shape: BoxShape.circle),
          ),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              text,
              style: const TextStyle(fontSize: 15, fontWeight: FontWeight.w600),
            ),
          ),
        ],
      ),
    );
  }
}

class _TripCard extends ConsumerStatefulWidget {
  const _TripCard({required this.shift, required this.progress});

  static const Duration offRouteAfter = Duration(seconds: 60);

  final DriverShiftResponse shift;
  final BusProgress? progress;

  @override
  ConsumerState<_TripCard> createState() => _TripCardState();
}

class _TripCardState extends ConsumerState<_TripCard> {
  String? _waitingTripId;
  DateTime? _waitingSince;
  Timer? _offRouteTimer;

  @override
  void dispose() {
    _offRouteTimer?.cancel();
    super.dispose();
  }

  bool _isOffRoute(String tripId) {
    final now = ref.read(clockProvider)().toUtc();
    if (_waitingTripId != tripId) {
      _waitingTripId = tripId;
      _waitingSince = now;
      _offRouteTimer?.cancel();
      _offRouteTimer = Timer(_TripCard.offRouteAfter, () {
        if (mounted) setState(() {});
      });
    }
    return now.difference(_waitingSince ?? now) >= _TripCard.offRouteAfter;
  }

  void _stopWaiting() {
    _waitingTripId = null;
    _waitingSince = null;
    _offRouteTimer?.cancel();
    _offRouteTimer = null;
  }

  @override
  Widget build(BuildContext context) {
    final shift = widget.shift;
    final trip = shift.currentTrip;
    final direction = trip?.direction;
    final percent = progressPercent(widget.progress, trip?.id);
    final String? progressNote;
    if (trip == null || percent != null) {
      _stopWaiting();
      progressNote = null;
    } else {
      progressNote = _isOffRoute(trip.id)
          ? 'Sin avance: el bus está fuera de la ruta'
          : 'Calculando avance…';
    }
    final origin = direction == null
        ? null
        : originOf(shift.routeEnds, direction);
    final destination = direction == null
        ? null
        : destinationOf(shift.routeEnds, direction);
    const soft = Color(0xFFCFE8DF);
    return Container(
      key: const ValueKey('trip-card'),
      padding: const EdgeInsets.all(20),
      decoration: BoxDecoration(
        color: MiBusColors.primary,
        borderRadius: BorderRadius.circular(24),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  trip == null
                      ? 'Sin vuelta en curso'
                      : 'Vuelta ${trip.sequence}',
                  style: const TextStyle(fontSize: 15, color: soft),
                ),
              ),
              if (percent != null) ...[
                const SizedBox(width: 8),
                Flexible(
                  child: Text(
                    '$percent % del recorrido',
                    key: const ValueKey('trip-progress-text'),
                    textAlign: TextAlign.end,
                    style: const TextStyle(fontSize: 15, color: soft),
                  ),
                ),
              ],
            ],
          ),
          const SizedBox(height: 10),
          Text(
            direction == null ? 'En turno' : directionName(direction),
            style: MiBusTypography.title.copyWith(
              fontSize: 34,
              height: 1.1,
              color: Colors.white,
              letterSpacing: -0.5,
            ),
          ),
          if (destination != null)
            Text(
              'hacia $destination',
              style: MiBusTypography.title.copyWith(
                fontSize: 22,
                fontWeight: FontWeight.w600,
                color: Colors.white,
              ),
            ),
          if (percent != null) ...[
            const SizedBox(height: 14),
            ClipRRect(
              borderRadius: BorderRadius.circular(6),
              child: LinearProgressIndicator(
                key: const ValueKey('trip-progress-bar'),
                value: percent / 100,
                minHeight: 12,
                color: MiBusColors.bus,
                backgroundColor: Colors.white.withValues(alpha: 0.2),
                semanticsLabel: 'Avance del recorrido',
                semanticsValue: '$percent %',
              ),
            ),
          ],
          if (progressNote != null) ...[
            const SizedBox(height: 14),
            Text(
              progressNote,
              key: const ValueKey('trip-progress-note'),
              style: const TextStyle(
                fontSize: 15,
                fontWeight: FontWeight.w600,
                color: soft,
              ),
            ),
          ],
          if (origin != null || destination != null) ...[
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: Text(
                    origin ?? '',
                    style: const TextStyle(fontSize: 14, color: soft),
                  ),
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    destination ?? '',
                    textAlign: TextAlign.end,
                    style: const TextStyle(fontSize: 14, color: soft),
                  ),
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}

class _NeighborCard extends StatelessWidget {
  const _NeighborCard({super.key, required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: MiBusColors.surface,
        border: Border.all(color: MiBusColors.border),
        borderRadius: BorderRadius.circular(16),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            label,
            style: const TextStyle(fontSize: 14, color: MiBusColors.muted),
          ),
          const SizedBox(height: 4),
          Text(
            value,
            style: const TextStyle(fontSize: 20, fontWeight: FontWeight.w700),
          ),
        ],
      ),
    );
  }
}

class _OccupancyPanel extends StatelessWidget {
  const _OccupancyPanel({
    required this.mark,
    required this.now,
    required this.enabled,
    required this.onPick,
  });

  final OccupancyMark? mark;
  final DateTime now;
  final bool enabled;
  final ValueChanged<Occupancy> onPick;

  @override
  Widget build(BuildContext context) {
    final mark = this.mark;
    final stale = mark == null || mark.isStale(now);
    final selected = stale ? null : mark.level;
    final hint = switch (mark) {
      null => 'Marca cómo va el bus.',
      _ when stale => 'Actualiza la ocupación.',
      OccupancyMark(pending: true) =>
        'Sin señal: se enviará cuando vuelva la conexión.',
      _ => null,
    };
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text('¿Cómo va el bus?', style: Theme.of(context).textTheme.labelLarge),
        const SizedBox(height: 10),
        for (final level in Occupancy.values) ...[
          if (level != Occupancy.values.first) const SizedBox(height: 10),
          Expanded(
            child: _OccupancyButton(
              level: level,
              selected: selected == level,
              pending: selected == level && mark!.pending,
              onTap: enabled ? () => onPick(level) : null,
            ),
          ),
        ],
        if (hint != null) ...[
          const SizedBox(height: 8),
          Text(
            hint,
            key: const ValueKey('occupancy-hint'),
            textAlign: TextAlign.center,
            style: TextStyle(
              fontSize: 15,
              fontWeight: FontWeight.w600,
              color: stale ? MiBusColors.warningText : MiBusColors.muted,
            ),
          ),
        ],
      ],
    );
  }
}

class _OccupancyButton extends StatelessWidget {
  const _OccupancyButton({
    required this.level,
    required this.selected,
    required this.pending,
    required this.onTap,
  });

  final Occupancy level;
  final bool selected;
  final bool pending;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final colors = OccupancyColors.of(level);
    return Semantics(
      button: true,
      selected: selected,
      label: pending
          ? 'Ocupación: ${level.label}, pendiente de envío'
          : 'Ocupación: ${level.label}',
      excludeSemantics: true,
      onTap: onTap,
      child: Material(
        color: selected ? colors.background : MiBusColors.surface,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(18),
          side: BorderSide(
            color: selected ? colors.accent : MiBusColors.borderInput,
            width: selected ? 3 : 1.5,
          ),
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          key: ValueKey('occupancy-${level.wireName.toLowerCase()}'),
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 72),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
              child: Row(
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  Container(
                    width: 16,
                    height: 16,
                    decoration: BoxDecoration(
                      color: colors.accent,
                      shape: BoxShape.circle,
                    ),
                  ),
                  const SizedBox(width: 12),
                  Flexible(
                    child: Text(
                      level.label,
                      style: TextStyle(
                        fontSize: 20,
                        fontWeight: selected
                            ? FontWeight.w700
                            : FontWeight.w500,
                        color: selected ? colors.text : MiBusColors.ink,
                      ),
                    ),
                  ),
                  if (pending) ...[
                    const SizedBox(width: 10),
                    Icon(Icons.schedule, size: 20, color: colors.text),
                  ],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _SwitchDirectionButton extends StatelessWidget {
  const _SwitchDirectionButton({
    required this.shift,
    required this.busy,
    required this.onPressed,
  });

  final DriverShiftResponse shift;
  final bool busy;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final current = shift.currentTrip?.direction ?? Direction.inbound;
    final destination = destinationOf(shift.routeEnds, current);
    final next = directionName(otherDirection(current));
    final label = destination == null
        ? 'Llegué al final · iniciar $next'
        : 'Llegué a $destination · iniciar $next';
    return ConstrainedBox(
      constraints: const BoxConstraints(minHeight: 68),
      child: OutlinedButton(
        key: const ValueKey('switch-direction'),
        onPressed: onPressed,
        style: OutlinedButton.styleFrom(
          side: const BorderSide(color: MiBusColors.primary, width: 2),
          shape: const RoundedRectangleBorder(
            borderRadius: BorderRadius.all(Radius.circular(18)),
          ),
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
          textStyle: const TextStyle(fontSize: 17, fontWeight: FontWeight.w700),
        ),
        child: busy
            ? const SizedBox.square(
                dimension: 26,
                child: CircularProgressIndicator(strokeWidth: 3),
              )
            : Text(label, textAlign: TextAlign.center),
      ),
    );
  }
}

class _SharingIndicator extends StatelessWidget {
  const _SharingIndicator({
    required this.tracking,
    required this.onOpenDiagnostics,
  });

  final TrackingView tracking;
  final VoidCallback onOpenDiagnostics;

  @override
  Widget build(BuildContext context) {
    final status = tracking.status;
    final (text, color) = switch (tracking) {
      TrackingView(running: false, starting: false) => (
        'No se está compartiendo tu ubicación',
        MiBusColors.dangerText,
      ),
      TrackingView(starting: false) when status != null => (
        trackingNotificationText(status),
        _colorFor(status.state),
      ),
      _ => ('Iniciando el envío de ubicación…', MiBusColors.muted),
    };
    return Semantics(
      label: text,
      hint: 'Mantén presionado para ver el diagnóstico',
      excludeSemantics: true,
      onLongPress: onOpenDiagnostics,
      child: InkWell(
        key: const ValueKey('sharing-indicator'),
        borderRadius: BorderRadius.circular(12),
        onLongPress: onOpenDiagnostics,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 48),
          child: Row(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Icon(Icons.location_on_outlined, size: 18, color: color),
              const SizedBox(width: 8),
              Flexible(
                child: Text(
                  text,
                  textAlign: TextAlign.center,
                  style: TextStyle(fontSize: 14, color: color),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  static Color _colorFor(TrackingState state) => switch (state) {
    TrackingState.sharing => MiBusColors.successText,
    TrackingState.starting || TrackingState.stopping => MiBusColors.muted,
    TrackingState.offline || TrackingState.gpsWeak => MiBusColors.warningText,
    TrackingState.gpsOff ||
    TrackingState.authLost ||
    TrackingState.shiftClosed => MiBusColors.dangerText,
  };
}
