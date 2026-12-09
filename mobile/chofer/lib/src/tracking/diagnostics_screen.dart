import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/providers.dart';
import '../app/widgets.dart';
import '../auth/auth_controller.dart';
import '../device/device_checks.dart';
import '../permissions/permission_flow.dart';
import '../permissions/permission_providers.dart';
import '../shift/start_timings.dart';
import 'protocol.dart';
import 'tracking_controller.dart';
import 'tracking_notification.dart';

class DiagnosticsScreen extends ConsumerStatefulWidget {
  const DiagnosticsScreen({super.key});

  @override
  ConsumerState<DiagnosticsScreen> createState() => _DiagnosticsScreenState();
}

class _DiagnosticsScreenState extends ConsumerState<DiagnosticsScreen> {
  @override
  void initState() {
    super.initState();
    unawaited(Future.microtask(_refresh));
  }

  Future<void> _refresh() async {
    if (!mounted) return;
    ref
      ..invalidate(connectionCheckProvider)
      ..invalidate(pendingPositionsProvider);
    await Future.wait([
      ref.read(trackingControllerProvider.notifier).refresh(),
      ref.read(permissionSummaryProvider.notifier).refresh(),
    ]);
  }

  @override
  Widget build(BuildContext context) {
    final auth = ref.watch(authControllerProvider);
    final device = ref.watch(deviceIdentityProvider);
    final tracking = ref.watch(trackingControllerProvider);
    final connection = ref.watch(connectionCheckProvider);
    final permissions = ref.watch(permissionSummaryProvider).value;
    final pending = ref.watch(pendingPositionsProvider);
    final timings = ref.watch(startTimingsProvider);
    final session = auth is SignedIn ? auth.session : null;
    return Scaffold(
      body: SafeArea(
        child: RefreshIndicator(
          onRefresh: _refresh,
          child: ListView(
            physics: const AlwaysScrollableScrollPhysics(),
            padding: const EdgeInsets.fromLTRB(16, 20, 16, 24),
            children: [
              ScreenHeader(title: 'Diagnóstico', onBack: () => context.pop()),
              const SizedBox(height: 14),
              _Section(
                title: 'Celular y servidor',
                rows: [
                  ('Servidor', mibusApiUrl),
                  (
                    'Conexión',
                    switch (connection) {
                      AsyncData(:final value) =>
                        value.reachable ? 'Conectado' : 'Sin conexión',
                      AsyncError() => 'Sin conexión',
                      _ => 'Revisando…',
                    },
                  ),
                  ('Desfase del reloj', _skewText(connection.value)),
                  ('Chofer', session?.driverName ?? '—'),
                  ('Central', session?.tenantName ?? '—'),
                  (
                    'Celular',
                    '${device.deviceModel} · ${_short(device.deviceId)}',
                  ),
                ],
              ),
              const SizedBox(height: 12),
              _Section(title: 'Permisos', rows: _permissionRows(permissions)),
              const SizedBox(height: 12),
              _Section(
                title: 'Envío de ubicación',
                rows: [
                  ('Servicio', tracking.running ? 'Activo' : 'Detenido'),
                  if (tracking.lastStop case final reason?)
                    ('Última parada', _stopText(reason)),
                  ('En cola (base local)', '$pending'),
                  ..._statusRows(tracking.status),
                ],
              ),
              if (timings != null) ...[
                const SizedBox(height: 12),
                _Section(
                  key: const ValueKey('start-timings'),
                  title: 'Último inicio de turno',
                  rows: _timingRows(timings),
                ),
              ],
              const SizedBox(height: 16),
              OutlinedButton.icon(
                key: const ValueKey('diagnostics-refresh'),
                onPressed: _refresh,
                icon: const Icon(Icons.refresh),
                label: const Text('Actualizar'),
              ),
            ],
          ),
        ),
      ),
    );
  }

  static List<(String, String)> _timingRows(StartTimings timings) {
    String show(Duration? elapsed) =>
        elapsed == null ? '—' : formatElapsed(elapsed);
    return [
      ('Permisos', show(timings.permissions)),
      ('Abrir turno en el servidor', show(timings.openShift)),
      ('Hasta En ruta', show(timings.toEnRoute)),
      ('Arranque del servicio', show(timings.serviceStart)),
      ('Primera señal del servicio', show(timings.firstStatus)),
    ];
  }

  static String _short(String id) => id.length > 8 ? id.substring(0, 8) : id;

  static String _skewText(ConnectionCheck? check) {
    final skew = check?.clockSkew;
    if (skew == null) return 'Sin dato';
    final seconds = skew.inSeconds;
    final sign = seconds > 0 ? '+' : '';
    final verdict = check!.clockWrong ? ' · activa la hora automática' : '';
    return '$sign$seconds s$verdict';
  }

  static String _stopText(StopReason reason) => switch (reason) {
    StopReason.ended => 'Turno terminado',
    StopReason.shiftClosed => 'Turno cerrado por el servidor',
    StopReason.authLost => 'Sesión cerrada',
    StopReason.error => 'Error',
  };

  static List<(String, String)> _permissionRows(PermissionSummary? summary) {
    if (summary == null) return const [('Estado', 'Revisando…')];
    String yesNo(bool value) => value ? 'Sí' : 'No';
    return [
      ('Ubicación', summary.location.label),
      (
        'Precisa',
        switch (summary.preciseLocation) {
          final bool precise => yesNo(precise),
          null => 'Desconocida',
        },
      ),
      ('GPS encendido', yesNo(summary.locationServiceEnabled)),
      ('Notificaciones', yesNo(summary.notifications)),
      ('Sin optimizar batería', yesNo(summary.ignoringBatteryOptimizations)),
    ];
  }

  static List<(String, String)> _statusRows(TrackingStatus? status) {
    if (status == null) return const [('Estado', 'Sin datos del servicio')];
    String time(DateTime? value) =>
        value == null ? '—' : formatLaPazTime(value);
    return [
      ('Estado', status.state.name),
      ('Aviso', trackingNotificationText(status)),
      ('Sesión', _short(status.sessionId)),
      ('Desde', time(status.startedAt)),
      ('Último fix', time(status.lastFixAt)),
      (
        'Precisión',
        status.lastAccuracyM == null
            ? '—'
            : '±${status.lastAccuracyM!.round()} m',
      ),
      ('Última confirmación', time(status.lastConfirmedAt)),
      ('Pendientes', '${status.pending}'),
      ('Encoladas', '${status.enqueued}'),
      ('Confirmadas', '${status.confirmed}'),
      ('Descartadas (> 50 m)', '${status.discardedInaccurate}'),
      ('Descartadas (lote inválido)', '${status.discardedInvalid}'),
      ('Descartadas (sin turno)', '${status.discardedNoShift}'),
      ('Perdidas (cola llena)', '${status.droppedOverflow}'),
      ('Reinicios del GPS', '${status.gpsRestarts}'),
      if (status.progress case final progress?)
        ('Avance', '${progress.progressM} / ${progress.routeLengthM} m'),
      (
        'Bus delante',
        status.neighbors?.ahead == null
            ? '—'
            : 'Int. ${status.neighbors!.ahead!.internalNumber}',
      ),
      (
        'Bus detrás',
        status.neighbors?.behind == null
            ? '—'
            : 'Int. ${status.neighbors!.behind!.internalNumber}',
      ),
      if (status.lastError case final error?)
        (
          'Último error',
          status.lastErrorAt == null
              ? error
              : '${formatLaPazTime(status.lastErrorAt!)} · $error',
        ),
    ];
  }
}

class _Section extends StatelessWidget {
  const _Section({super.key, required this.title, required this.rows});

  final String title;
  final List<(String, String)> rows;

  @override
  Widget build(BuildContext context) {
    return SectionCard(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(title, style: Theme.of(context).textTheme.titleLarge),
          const SizedBox(height: 8),
          for (final (label, value) in rows)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 4),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Expanded(
                    flex: 5,
                    child: Text(
                      label,
                      style: const TextStyle(
                        fontSize: 15,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  Expanded(
                    flex: 6,
                    child: SelectableText(
                      value,
                      style: const TextStyle(fontSize: 15),
                    ),
                  ),
                ],
              ),
            ),
        ],
      ),
    );
  }
}

String formatElapsed(Duration elapsed) {
  final ms = elapsed.inMilliseconds;
  if (ms < 1000) return '$ms ms';
  return '${(ms / 1000).toStringAsFixed(1).replaceAll('.', ',')} s';
}
