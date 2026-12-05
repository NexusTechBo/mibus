import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/routes.dart';
import '../app/theme.dart';
import '../app/widgets.dart';
import '../auth/auth_controller.dart';
import 'assignment_provider.dart';

enum _MenuAction { logout, dev }

class StartShiftScreen extends ConsumerWidget {
  const StartShiftScreen({super.key});

  Future<void> _confirmLogout(BuildContext context, WidgetRef ref) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('¿Cerrar sesión?'),
        content: const Text(
          'Para volver a entrar necesitarás tu CI y tu PIN.',
          style: TextStyle(fontSize: 18),
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: const Text('Cancelar'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: const Text('Cerrar sesión'),
          ),
        ],
      ),
    );
    if (confirmed ?? false) {
      await ref.read(authControllerProvider.notifier).logout();
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final auth = ref.watch(authControllerProvider);
    if (auth is! SignedIn) return const Scaffold();
    final session = auth.session;
    final assignment = ref.watch(assignmentProvider);
    final activeShift = assignment.value?.activeShift;
    final textTheme = Theme.of(context).textTheme;
    final lineCode =
        activeShift?.line.code ?? assignment.value?.suggestedBus?.lineCode;
    return Scaffold(
      body: SafeArea(
        child: RefreshIndicator(
          onRefresh: () async {
            try {
              ref.invalidate(assignmentProvider);
              await ref.read(assignmentProvider.future);
            } on Exception catch (_) {}
          },
          child: ListView(
            padding: const EdgeInsets.fromLTRB(20, 24, 12, 24),
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          lineCode == null
                              ? session.tenantName
                              : 'Línea $lineCode · ${session.tenantName}',
                          style: textTheme.bodyMedium?.copyWith(
                            color: MiBusColors.muted,
                          ),
                        ),
                        const SizedBox(height: 2),
                        Text(
                          'Hola, ${session.firstName}',
                          style: textTheme.headlineMedium,
                        ),
                      ],
                    ),
                  ),
                  PopupMenuButton<_MenuAction>(
                    tooltip: 'Más opciones',
                    iconSize: 32,
                    padding: const EdgeInsets.all(16),
                    onSelected: (action) => switch (action) {
                      _MenuAction.logout => _confirmLogout(context, ref),
                      _MenuAction.dev => context.push(AppRoutes.dev),
                    },
                    itemBuilder: (context) => [
                      PopupMenuItem(
                        value: _MenuAction.logout,
                        enabled:
                            assignment.hasError ||
                            (assignment.hasValue && activeShift == null),
                        height: ChoferSizes.minTouch,
                        child: const Text(
                          'Cerrar sesión',
                          style: TextStyle(fontSize: 18),
                        ),
                      ),
                      const PopupMenuItem(
                        value: _MenuAction.dev,
                        height: ChoferSizes.minTouch,
                        child: Text(
                          'Prueba de ubicación',
                          style: TextStyle(fontSize: 18),
                        ),
                      ),
                    ],
                  ),
                ],
              ),
              const SizedBox(height: 20),
              Padding(
                padding: const EdgeInsets.only(right: 8),
                child: switch (assignment) {
                  AsyncData(:final value) => _AssignmentCard(value),
                  AsyncError() => const MessageBanner(
                    message:
                        'No se pudo cargar tu asignación. Desliza hacia abajo '
                        'para reintentar.',
                    tone: BannerTone.warning,
                  ),
                  _ => const Center(
                    child: Padding(
                      padding: EdgeInsets.all(24),
                      child: CircularProgressIndicator(),
                    ),
                  ),
                },
              ),
              const SizedBox(height: 20),
              Padding(
                padding: const EdgeInsets.only(right: 8),
                child: Text(
                  'Iniciar turno desde la app llega en la próxima versión.',
                  textAlign: TextAlign.center,
                  style: textTheme.bodyLarge,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _AssignmentCard extends StatelessWidget {
  const _AssignmentCard(this.assignment);

  final DriverAssignmentResponse assignment;

  @override
  Widget build(BuildContext context) {
    final active = assignment.activeShift;
    final suggested = assignment.suggestedBus;
    final (heading, internalNumber, plate) = active != null
        ? ('Turno activo', active.bus.internalNumber, active.bus.plate)
        : suggested != null
        ? ('Bus asignado hoy', suggested.internalNumber, suggested.plate)
        : ('Sin bus asignado', null, null);
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(18),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(heading, style: Theme.of(context).textTheme.labelLarge),
            if (internalNumber != null) ...[
              const SizedBox(height: 12),
              Row(
                children: [
                  Container(
                    width: 64,
                    height: 64,
                    decoration: BoxDecoration(
                      color: MiBusColors.bus,
                      borderRadius: BorderRadius.circular(16),
                    ),
                    child: const Icon(
                      Icons.directions_bus_outlined,
                      size: 34,
                      color: MiBusColors.onBus,
                    ),
                  ),
                  const SizedBox(width: 16),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Interno $internalNumber',
                          style: Theme.of(context).textTheme.headlineSmall,
                        ),
                        if (plate != null)
                          Text(
                            'Placa $plate',
                            style: const TextStyle(
                              fontSize: 16,
                              color: MiBusColors.label,
                            ),
                          ),
                      ],
                    ),
                  ),
                ],
              ),
            ],
          ],
        ),
      ),
    );
  }
}
