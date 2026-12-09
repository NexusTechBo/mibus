import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../app/routes.dart';
import '../app/theme.dart';
import '../app/widgets.dart';
import '../auth/auth_controller.dart';
import '../auth/logout_dialog.dart';
import '../device/device_checks.dart';
import '../permissions/missing_permissions_banner.dart';
import '../permissions/permission_flow.dart';
import '../permissions/permission_providers.dart';
import 'assignment_provider.dart';
import 'shift_controller.dart';
import 'shift_format.dart';

enum _MenuAction { diagnostics, logout }

class StartShiftScreen extends ConsumerStatefulWidget {
  const StartShiftScreen({super.key});

  @override
  ConsumerState<StartShiftScreen> createState() => _StartShiftScreenState();
}

class _StartShiftScreenState extends ConsumerState<StartShiftScreen> {
  late final AppLifecycleListener _lifecycle;
  DriverBusOptionResponse? _chosenBus;
  Direction _direction = Direction.outbound;
  bool _busy = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(onResume: _refreshChecks);
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  void _refreshChecks() {
    ref
      ..invalidate(connectionCheckProvider)
      ..invalidate(batteryCheckProvider);
  }

  Future<void> _refreshAll() async {
    _refreshChecks();
    ref.read(shiftControllerProvider.notifier).refresh();
    await ref.read(permissionSummaryProvider.notifier).refresh();
    try {
      await ref.read(assignmentProvider.future);
    } on Exception catch (_) {}
  }

  Future<void> _chooseBus() async {
    final bus = await context.push<DriverBusOptionResponse>(
      AppRoutes.chooseBus,
    );
    if (bus != null && mounted) {
      setState(() {
        _chosenBus = bus;
        _error = null;
      });
    }
  }

  Future<void> _start(
    DriverBusOptionResponse bus, {
    bool takeover = false,
  }) async {
    setState(() {
      _busy = true;
      _error = null;
    });
    ref.read(shiftControllerProvider.notifier).clearNotice();
    final outcome = await ref
        .read(shiftControllerProvider.notifier)
        .start(busId: bus.id, direction: _direction, takeover: takeover);
    if (!mounted) return;
    switch (outcome) {
      case StartSucceeded():
        setState(() => _busy = false);
      case StartNeedsTakeover():
        final accepted = await showConfirmDialog(
          context,
          title: '¿Tomar el bus?',
          message: outcome.question,
          confirmLabel: 'Tomar el bus',
        );
        if (!mounted) return;
        if (accepted) {
          await _start(bus, takeover: true);
        } else {
          setState(() => _busy = false);
        }
      case StartFailed(
        :final message,
        :final reloadBuses,
        :final needsPermissions,
      ):
        setState(() {
          _busy = false;
          _error = needsPermissions ? null : message;
          if (reloadBuses) _chosenBus = null;
        });
        if (reloadBuses) ref.invalidate(assignmentProvider);
    }
  }

  @override
  Widget build(BuildContext context) {
    final auth = ref.watch(authControllerProvider);
    if (auth is! SignedIn) return const Scaffold();
    final session = auth.session;
    final assignment = ref.watch(assignmentProvider);
    final shiftState = ref.watch(shiftControllerProvider);
    final value = assignment.value;
    final bus = _chosenBus ?? value?.suggestedBus;
    final driver = value?.driver;
    final licenseExpired = driver?.licenseExpired ?? false;
    final connection = ref.watch(connectionCheckProvider);
    final lineCode = bus?.lineCode;
    final canLogout =
        !shiftState.onShift &&
        (assignment.hasError ||
            (assignment.hasValue && value?.activeShift == null));
    return Scaffold(
      body: SafeArea(
        child: RefreshIndicator(
          onRefresh: _refreshAll,
          child: FillScrollView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(20, 20, 20, 24),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                _Header(
                  subtitle: lineCode == null
                      ? session.tenantName
                      : 'Línea $lineCode · ${session.tenantName}',
                  greeting: 'Hola, ${session.firstName}',
                  canLogout: canLogout,
                  onHistory: () => context.push(AppRoutes.history),
                  onMenu: (action) => switch (action) {
                    _MenuAction.diagnostics => context.push(
                      AppRoutes.diagnostics,
                    ),
                    _MenuAction.logout => confirmLogout(context, ref),
                  },
                ),
                const SizedBox(height: 18),
                if (shiftState.notice case final notice?) ...[
                  MessageBanner(
                    key: const ValueKey('shift-notice'),
                    message: notice,
                    tone: BannerTone.warning,
                    actionLabel: 'Entendido',
                    actionKey: const ValueKey('shift-notice-dismiss'),
                    onAction: () => ref
                        .read(shiftControllerProvider.notifier)
                        .clearNotice(),
                  ),
                  const SizedBox(height: 14),
                ],
                if (driver != null && driver.licenseExpired) ...[
                  MessageBanner(
                    key: const ValueKey('license-expired'),
                    message:
                        'Tu licencia venció el '
                        '${formatIsoDate(driver.licenseExpiresOn)}. No puedes '
                        'iniciar turno: habla con la central.',
                  ),
                  const SizedBox(height: 14),
                ] else if (driver != null && driver.licenseExpiringSoon) ...[
                  MessageBanner(
                    key: const ValueKey('license-expiring'),
                    message:
                        'Tu licencia vence el '
                        '${formatIsoDate(driver.licenseExpiresOn)}. '
                        'Renuévala a tiempo.',
                    tone: BannerTone.warning,
                  ),
                  const SizedBox(height: 14),
                ],
                _BusCard(
                  bus: bus,
                  chosen: _chosenBus != null,
                  loading:
                      bus == null &&
                      !assignment.hasValue &&
                      !assignment.hasError,
                  failed:
                      bus == null &&
                      assignment.hasError &&
                      !assignment.hasValue,
                  onChoose: _busy ? null : _chooseBus,
                ),
                const SizedBox(height: 18),
                _DirectionPicker(
                  routeEnds: bus?.routeEnds ?? const [],
                  selected: _direction,
                  onChanged: _busy
                      ? null
                      : (direction) => setState(() => _direction = direction),
                ),
                const SizedBox(height: 18),
                _ChecksCard(
                  permissions: ref.watch(permissionSummaryProvider),
                  connection: connection,
                  battery: ref.watch(batteryCheckProvider),
                ),
                if (connection.value?.clockWrong ?? false) ...[
                  const SizedBox(height: 14),
                  const MessageBanner(
                    key: ValueKey('clock-wrong'),
                    message:
                        'La hora del celular no es correcta. Activa la hora '
                        'automática.',
                    tone: BannerTone.warning,
                  ),
                ],
                const SizedBox(height: 14),
                const MissingPermissionsBanner(),
                if (_error case final error?) ...[
                  const SizedBox(height: 14),
                  MessageBanner(
                    key: const ValueKey('start-error'),
                    message: error,
                  ),
                ],
                const SizedBox(height: 18),
                const Spacer(),
                PrimaryActionButton(
                  key: const ValueKey('start-shift'),
                  label: 'Iniciar turno',
                  icon: Icons.play_arrow_rounded,
                  busy: _busy,
                  onPressed: bus == null || licenseExpired
                      ? null
                      : () => _start(bus),
                ),
                const SizedBox(height: 10),
                Text(
                  'Tu ubicación solo se comparte mientras el turno está activo.',
                  textAlign: TextAlign.center,
                  style: Theme.of(context).textTheme.bodySmall,
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _Header extends StatelessWidget {
  const _Header({
    required this.subtitle,
    required this.greeting,
    required this.canLogout,
    required this.onHistory,
    required this.onMenu,
  });

  final String subtitle;
  final String greeting;
  final bool canLogout;
  final VoidCallback onHistory;
  final void Function(_MenuAction action) onMenu;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                subtitle,
                style: textTheme.bodyMedium?.copyWith(color: MiBusColors.muted),
              ),
              const SizedBox(height: 2),
              Text(greeting, style: textTheme.headlineMedium),
            ],
          ),
        ),
        const SizedBox(width: 8),
        SquareIconButton(
          key: const ValueKey('open-history'),
          icon: Icons.insights,
          tooltip: 'Mis turnos',
          onPressed: onHistory,
        ),
        PopupMenuButton<_MenuAction>(
          tooltip: 'Más opciones',
          iconSize: 32,
          padding: const EdgeInsets.all(16),
          onSelected: onMenu,
          itemBuilder: (context) => [
            const PopupMenuItem(
              value: _MenuAction.diagnostics,
              height: ChoferSizes.minTouch,
              child: Text('Diagnóstico', style: TextStyle(fontSize: 18)),
            ),
            PopupMenuItem(
              value: _MenuAction.logout,
              enabled: canLogout,
              height: ChoferSizes.minTouch,
              child: const Text(
                'Cerrar sesión',
                style: TextStyle(fontSize: 18),
              ),
            ),
          ],
        ),
      ],
    );
  }
}

class _BusCard extends StatelessWidget {
  const _BusCard({
    required this.bus,
    required this.chosen,
    required this.loading,
    required this.failed,
    required this.onChoose,
  });

  final DriverBusOptionResponse? bus;
  final bool chosen;
  final bool loading;
  final bool failed;
  final VoidCallback? onChoose;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    final bus = this.bus;
    if (loading) {
      return const SectionCard(
        child: Center(
          child: Padding(
            padding: EdgeInsets.all(12),
            child: CircularProgressIndicator(),
          ),
        ),
      );
    }
    if (bus == null) {
      return SectionCard(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              failed ? 'No se pudo cargar tu bus asignado' : 'Sin bus asignado',
              style: textTheme.labelLarge,
            ),
            const SizedBox(height: 8),
            Text(
              failed
                  ? 'Desliza hacia abajo para reintentar o elige el bus.'
                  : 'Elige el bus con el que vas a salir.',
              style: textTheme.bodyLarge,
            ),
            const SizedBox(height: 14),
            OutlinedButton(
              key: const ValueKey('choose-bus'),
              onPressed: onChoose,
              child: const Text('Elegir bus'),
            ),
          ],
        ),
      );
    }
    return SectionCard(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            chosen ? 'Bus elegido' : 'Bus asignado hoy',
            style: textTheme.labelLarge,
          ),
          const SizedBox(height: 12),
          Row(
            children: [
              const BusBadge(),
              const SizedBox(width: 16),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Interno ${bus.internalNumber}',
                      style: textTheme.headlineSmall,
                    ),
                    Text(
                      'Placa ${bus.plate}',
                      style: const TextStyle(
                        fontSize: 16,
                        color: MiBusColors.label,
                      ),
                    ),
                    if (bus.inShift) ...[
                      const SizedBox(height: 6),
                      const InShiftBadge(),
                    ],
                  ],
                ),
              ),
              const SizedBox(width: 8),
              OutlinedButton(
                key: const ValueKey('change-bus'),
                onPressed: onChoose,
                style: OutlinedButton.styleFrom(
                  padding: const EdgeInsets.symmetric(horizontal: 14),
                  textStyle: const TextStyle(
                    fontSize: 16,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                child: const Text('Cambiar'),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

class BusBadge extends StatelessWidget {
  const BusBadge({super.key, this.size = 64});

  final double size;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: MiBusColors.bus,
        borderRadius: BorderRadius.circular(size / 4),
      ),
      child: Icon(
        Icons.directions_bus_outlined,
        size: size * 0.53,
        color: MiBusColors.onBus,
      ),
    );
  }
}

class InShiftBadge extends StatelessWidget {
  const InShiftBadge({super.key});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
      decoration: BoxDecoration(
        color: MiBusColors.warningBackground,
        borderRadius: BorderRadius.circular(8),
      ),
      child: const Text(
        'En turno',
        style: TextStyle(
          fontSize: 13,
          fontWeight: FontWeight.w700,
          color: MiBusColors.warningText,
        ),
      ),
    );
  }
}

class _DirectionPicker extends StatelessWidget {
  const _DirectionPicker({
    required this.routeEnds,
    required this.selected,
    required this.onChanged,
  });

  final List<RouteEndResponse> routeEnds;
  final Direction selected;
  final ValueChanged<Direction>? onChanged;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Text(
          'Sentido de salida',
          style: Theme.of(context).textTheme.labelLarge,
        ),
        const SizedBox(height: 10),
        IntrinsicHeight(
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              for (final direction in Direction.values) ...[
                if (direction != Direction.values.first)
                  const SizedBox(width: 10),
                Expanded(
                  child: _DirectionOption(
                    key: ValueKey('direction-${direction.value.toLowerCase()}'),
                    title: directionName(direction),
                    destination: destinationOf(routeEnds, direction),
                    selected: direction == selected,
                    onTap: onChanged == null
                        ? null
                        : () => onChanged!(direction),
                  ),
                ),
              ],
            ],
          ),
        ),
      ],
    );
  }
}

class _DirectionOption extends StatelessWidget {
  const _DirectionOption({
    super.key,
    required this.title,
    required this.destination,
    required this.selected,
    required this.onTap,
  });

  final String title;
  final String? destination;
  final bool selected;
  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final foreground = selected ? MiBusColors.primaryDark : MiBusColors.ink;
    return Semantics(
      button: true,
      selected: selected,
      child: Material(
        color: selected ? MiBusColors.primarySoft : MiBusColors.surface,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(16),
          side: BorderSide(
            color: selected ? MiBusColors.primary : MiBusColors.borderInput,
            width: selected ? 2.5 : 1.5,
          ),
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 76),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 10),
              child: Column(
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  Text(
                    title,
                    textAlign: TextAlign.center,
                    style: TextStyle(
                      fontSize: 18,
                      fontWeight: FontWeight.w700,
                      color: foreground,
                    ),
                  ),
                  if (destination case final destination?)
                    Text(
                      'a $destination',
                      textAlign: TextAlign.center,
                      style: TextStyle(
                        fontSize: 14,
                        color: selected ? foreground : MiBusColors.muted,
                      ),
                    ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

enum CheckTone { ok, warning, bad, pending }

class _ChecksCard extends StatelessWidget {
  const _ChecksCard({
    required this.permissions,
    required this.connection,
    required this.battery,
  });

  final AsyncValue<PermissionSummary> permissions;
  final AsyncValue<ConnectionCheck> connection;
  final AsyncValue<BatteryCheck?> battery;

  @override
  Widget build(BuildContext context) {
    final gps = switch (permissions.value) {
      null when permissions.hasError => ('Sin dato', CheckTone.warning),
      null => ('Revisando…', CheckTone.pending),
      final PermissionSummary summary when summary.canTrack => (
        'Activa',
        CheckTone.ok,
      ),
      final PermissionSummary summary when !summary.hasRequiredPermissions => (
        'Sin permiso',
        CheckTone.bad,
      ),
      _ => ('Apagada', CheckTone.bad),
    };
    final link = switch (connection) {
      AsyncData(:final value) when value.reachable => (
        'Conectado',
        CheckTone.ok,
      ),
      AsyncData() || AsyncError() => ('Sin conexión', CheckTone.warning),
      _ => ('Revisando…', CheckTone.pending),
    };
    final power = switch (battery) {
      AsyncData(value: final BatteryCheck check) when check.low => (
        '${check.level} % · conecta el cargador',
        CheckTone.warning,
      ),
      AsyncData(value: final BatteryCheck check) when check.charging => (
        '${check.level} % · cargando',
        CheckTone.ok,
      ),
      AsyncData(value: final BatteryCheck check) => (
        '${check.level} %',
        CheckTone.ok,
      ),
      AsyncData() || AsyncError() => ('Sin dato', CheckTone.pending),
      _ => ('Revisando…', CheckTone.pending),
    };
    final clockWrong = connection.value?.clockWrong ?? false;
    return SectionCard(
      padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 4),
      child: Column(
        children: [
          CheckRow(
            key: const ValueKey('check-gps'),
            label: 'Ubicación (GPS)',
            value: gps.$1,
            tone: gps.$2,
          ),
          const Divider(height: 1),
          CheckRow(
            key: const ValueKey('check-connection'),
            label: 'Conexión',
            value: link.$1,
            tone: link.$2,
          ),
          const Divider(height: 1),
          CheckRow(
            key: const ValueKey('check-battery'),
            label: 'Batería',
            value: power.$1,
            tone: power.$2,
          ),
          if (clockWrong) ...[
            const Divider(height: 1),
            const CheckRow(
              key: ValueKey('check-clock'),
              label: 'Hora del celular',
              value: 'Incorrecta',
              tone: CheckTone.bad,
            ),
          ],
        ],
      ),
    );
  }
}

class CheckRow extends StatelessWidget {
  const CheckRow({
    super.key,
    required this.label,
    required this.value,
    required this.tone,
  });

  final String label;
  final String value;
  final CheckTone tone;

  @override
  Widget build(BuildContext context) {
    final (color, icon) = switch (tone) {
      CheckTone.ok => (MiBusColors.successText, Icons.check_rounded),
      CheckTone.warning => (
        MiBusColors.warningText,
        Icons.warning_amber_rounded,
      ),
      CheckTone.bad => (MiBusColors.dangerText, Icons.error_outline_rounded),
      CheckTone.pending => (MiBusColors.muted, Icons.more_horiz_rounded),
    };
    return Semantics(
      label: '$label: $value',
      excludeSemantics: true,
      child: Padding(
        padding: const EdgeInsets.symmetric(vertical: 12),
        child: Row(
          children: [
            Expanded(
              flex: 5,
              child: Text(label, style: const TextStyle(fontSize: 16)),
            ),
            const SizedBox(width: 8),
            Expanded(
              flex: 6,
              child: Row(
                mainAxisAlignment: MainAxisAlignment.end,
                children: [
                  Icon(icon, size: 20, color: color),
                  const SizedBox(width: 6),
                  Flexible(
                    child: Text(
                      value,
                      textAlign: TextAlign.end,
                      style: TextStyle(
                        fontSize: 16,
                        fontWeight: FontWeight.w600,
                        color: color,
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
