import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../permissions/permission_flow.dart';
import '../tracking/protocol.dart';
import '../tracking/tracking_notification.dart';
import 'chofer_poc_controller.dart';

class PocScreen extends StatefulWidget {
  const PocScreen({
    super.key,
    required this.controller,
    required this.driverName,
    this.onReviewPermissions,
  });

  final ChoferPocController controller;

  final String driverName;

  final VoidCallback? onReviewPermissions;

  @override
  State<PocScreen> createState() => _PocScreenState();
}

class _PocScreenState extends State<PocScreen> {
  late final AppLifecycleListener _lifecycle;

  @override
  void initState() {
    super.initState();
    unawaited(widget.controller.init());
    _lifecycle = AppLifecycleListener(
      onResume: () => unawaited(widget.controller.refresh()),
    );
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Prueba de ubicación')),
      body: ListenableBuilder(
        listenable: widget.controller,
        builder: (context, _) {
          final controller = widget.controller;
          return ListView(
            padding: const EdgeInsets.all(16),
            children: [
              _ConfigCard(driverName: widget.driverName),
              const SizedBox(height: 12),
              _PermissionsCard(summary: controller.permissionSummary),
              const SizedBox(height: 16),
              _StartStopButton(
                running: controller.isRunning,
                busy: controller.isBusy,
                onStart: controller.start,
                onStop: controller.finish,
              ),
              if (controller.message case final message?) ...[
                const SizedBox(height: 12),
                _MessageBanner(message: message),
              ],
              if (controller.permissionSummary?.hasRequiredPermissions ==
                      false &&
                  widget.onReviewPermissions != null) ...[
                const SizedBox(height: 12),
                OutlinedButton(
                  key: const ValueKey('review-permissions'),
                  onPressed: widget.onReviewPermissions,
                  child: const Text('Revisar permisos'),
                ),
              ],
              const SizedBox(height: 16),
              _StatusCard(
                status: controller.status,
                running: controller.isRunning,
                lastStop: controller.lastStop,
              ),
            ],
          );
        },
      ),
    );
  }
}

class _ConfigCard extends StatelessWidget {
  const _ConfigCard({required this.driverName});

  final String driverName;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Configuración',
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 8),
            _Row(label: 'Servidor', value: mibusApiUrl),
            const _Row(label: 'Transporte', value: 'SignalR'),
            _Row(label: 'Chofer', value: driverName),
          ],
        ),
      ),
    );
  }
}

class _PermissionsCard extends StatelessWidget {
  const _PermissionsCard({required this.summary});

  final PermissionSummary? summary;

  @override
  Widget build(BuildContext context) {
    final summary = this.summary;
    String yesNo(bool value) => value ? 'Sí' : 'No';
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Permisos', style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            if (summary == null)
              const Text('Revisando…')
            else ...[
              _Row(label: 'Ubicación', value: summary.location.label),
              _Row(
                label: 'Precisa',
                value: switch (summary.preciseLocation) {
                  final bool precise => yesNo(precise),
                  null => 'Desconocida',
                },
              ),
              _Row(
                label: 'GPS encendido',
                value: yesNo(summary.locationServiceEnabled),
              ),
              _Row(
                label: 'Notificaciones',
                value: yesNo(summary.notifications),
              ),
              _Row(
                label: 'Sin optimizar batería',
                value: yesNo(summary.ignoringBatteryOptimizations),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _StartStopButton extends StatelessWidget {
  const _StartStopButton({
    required this.running,
    required this.busy,
    required this.onStart,
    required this.onStop,
  });

  final bool running;
  final bool busy;
  final VoidCallback onStart;
  final VoidCallback onStop;

  @override
  Widget build(BuildContext context) {
    final colors = Theme.of(context).colorScheme;
    return SizedBox(
      height: 72,
      child: FilledButton(
        style: FilledButton.styleFrom(
          backgroundColor: running ? colors.error : colors.primary,
          foregroundColor: running ? colors.onError : colors.onPrimary,
          textStyle: const TextStyle(fontSize: 22, fontWeight: FontWeight.bold),
        ),
        onPressed: busy ? null : (running ? onStop : onStart),
        child: Text(
          busy
              ? 'Espera…'
              : running
              ? 'Detener envío'
              : 'Iniciar envío',
        ),
      ),
    );
  }
}

class _MessageBanner extends StatelessWidget {
  const _MessageBanner({required this.message});

  final String message;

  @override
  Widget build(BuildContext context) {
    final colors = Theme.of(context).colorScheme;
    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: colors.errorContainer,
        borderRadius: BorderRadius.circular(8),
      ),
      child: Text(
        message,
        style: TextStyle(fontSize: 16, color: colors.onErrorContainer),
      ),
    );
  }
}

class _StatusCard extends StatelessWidget {
  const _StatusCard({
    required this.status,
    required this.running,
    required this.lastStop,
  });

  final TrackingStatus? status;
  final bool running;
  final StopReason? lastStop;

  @override
  Widget build(BuildContext context) {
    final status = this.status;
    String time(DateTime? value) =>
        value == null ? '—' : formatLaPazTime(value);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Envío', style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            if (lastStop case final reason?)
              _Row(label: 'Última parada', value: reason.name),
            if (status == null)
              Text(running ? 'Esperando datos del servicio…' : 'Detenido')
            else ...[
              _Row(label: 'Estado', value: status.state.name),
              _Row(label: 'Aviso', value: trackingNotificationText(status)),
              _Row(label: 'Sesión', value: status.sessionId.substring(0, 8)),
              _Row(label: 'Último fix', value: time(status.lastFixAt)),
              _Row(
                label: 'Precisión',
                value: status.lastAccuracyM == null
                    ? '—'
                    : '±${status.lastAccuracyM!.round()} m',
              ),
              _Row(
                label: 'Última confirmación',
                value: time(status.lastConfirmedAt),
              ),
              _Row(label: 'En cola', value: '${status.pending}'),
              _Row(label: 'Encoladas', value: '${status.enqueued}'),
              _Row(label: 'Confirmadas', value: '${status.confirmed}'),
              _Row(
                label: 'Descartadas (> 50 m)',
                value: '${status.discardedInaccurate}',
              ),
              _Row(
                label: 'Descartadas (lote inválido)',
                value: '${status.discardedInvalid}',
              ),
              _Row(
                label: 'Descartadas (sin turno)',
                value: '${status.discardedNoShift}',
              ),
              _Row(
                label: 'Perdidas (cola llena)',
                value: '${status.droppedOverflow}',
              ),
              _Row(label: 'Reinicios del GPS', value: '${status.gpsRestarts}'),
              if (status.progress case final progress?)
                _Row(
                  label: 'Avance',
                  value: '${progress.progressM} / ${progress.routeLengthM} m',
                ),
              if (status.neighbors case final neighbors?) ...[
                _Row(
                  label: 'Bus delante',
                  value: neighbors.ahead == null
                      ? '—'
                      : 'Int. ${neighbors.ahead!.internalNumber}',
                ),
                _Row(
                  label: 'Bus detrás',
                  value: neighbors.behind == null
                      ? '—'
                      : 'Int. ${neighbors.behind!.internalNumber}',
                ),
              ],
              if (status.lastError case final error?)
                _Row(
                  label: 'Último error',
                  value: status.lastErrorAt == null
                      ? error
                      : '${formatLaPazTime(status.lastErrorAt!)} · $error',
                ),
            ],
          ],
        ),
      ),
    );
  }
}

class _Row extends StatelessWidget {
  const _Row({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          SizedBox(
            width: 150,
            child: Text(
              label,
              style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w600),
            ),
          ),
          Expanded(
            child: SelectableText(value, style: const TextStyle(fontSize: 16)),
          ),
        ],
      ),
    );
  }
}
