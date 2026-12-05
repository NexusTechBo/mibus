import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../permissions/permission_flow.dart';
import '../tracking/tracking_stats.dart';
import 'chofer_poc_controller.dart';

class PocScreen extends StatefulWidget {
  const PocScreen({
    super.key,
    required this.controller,
    required this.driverName,
  });

  final ChoferPocController controller;

  final String driverName;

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
      onResume: () => unawaited(widget.controller.refreshPermissions()),
    );
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  Future<bool> _explain(PermissionStep step) async {
    final accepted = await showDialog<bool>(
      context: context,
      barrierDismissible: false,
      builder: (context) => AlertDialog(
        title: Text(step.title),
        content: Text(step.explanation, style: const TextStyle(fontSize: 18)),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: const Text('Ahora no'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: const Text('Continuar'),
          ),
        ],
      ),
    );
    return accepted ?? false;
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
                onStart: () => controller.start(_explain),
                onStop: controller.stop,
              ),
              if (controller.message case final message?) ...[
                const SizedBox(height: 12),
                _MessageBanner(message: message),
              ],
              const SizedBox(height: 16),
              _StatsCard(
                stats: controller.stats,
                running: controller.isRunning,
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

class _StatsCard extends StatelessWidget {
  const _StatsCard({required this.stats, required this.running});

  final TrackingStats? stats;
  final bool running;

  @override
  Widget build(BuildContext context) {
    final stats = this.stats;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Envío', style: Theme.of(context).textTheme.titleLarge),
            const SizedBox(height: 8),
            if (stats == null)
              Text(running ? 'Esperando datos del servicio…' : 'Detenido')
            else ...[
              _Row(
                label: 'Última posición',
                value: stats.lastFixAt == null
                    ? 'Esperando GPS'
                    : formatLaPazTime(stats.lastFixAt!),
              ),
              _Row(label: 'Enviadas', value: '${stats.sent}'),
              _Row(label: 'Confirmadas', value: '${stats.confirmed}'),
              _Row(label: 'Pendientes', value: '${stats.pending}'),
              _Row(label: 'Errores', value: '${stats.errors}'),
              _Row(
                label: 'Rechazadas (lote inválido)',
                value: '${stats.rejected}',
              ),
              _Row(
                label: 'Descartadas (> 50 m)',
                value: '${stats.discardedInaccurate}',
              ),
              _Row(
                label: 'Perdidas (cola llena)',
                value: '${stats.droppedOverflow}',
              ),
              _Row(label: 'Reinicios del GPS', value: '${stats.gpsRestarts}'),
              _Row(label: 'Sesión', value: stats.sessionId.substring(0, 8)),
              if (stats.lastError case final error?)
                _Row(
                  label: 'Último error',
                  value: stats.lastErrorAt == null
                      ? error
                      : '${formatLaPazTime(stats.lastErrorAt!)} · $error',
                ),
              if (stats.csvPath case final path?)
                _Row(label: 'CSV', value: path),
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
