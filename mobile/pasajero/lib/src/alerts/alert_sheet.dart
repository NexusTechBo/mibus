import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/routes.dart';
import 'arrival_alert_monitor.dart';
import 'arrival_alert_store.dart';

const String preciseAlertText =
    'Para un aviso más preciso, deja MiBus abierta.';

const String noBusAlertText =
    'Ahora no hay buses en camino: solo te avisaremos con MiBus abierta.';

const String notificationsOffText =
    'Activa las notificaciones de MiBus en los ajustes del celular para recibir el aviso.';

const String alertChannelOffText =
    'Los «Avisos de llegada» están desactivados en los ajustes del celular. Actívalos para recibir el aviso.';

String alertTrackingText({required bool hasBus}) =>
    hasBus ? preciseAlertText : noBusAlertText;

Future<void> showArrivalAlertSheet(BuildContext context) =>
    showModalBottomSheet<void>(
      context: context,
      showDragHandle: true,
      isScrollControlled: true,
      builder: (_) => const ArrivalAlertSheet(),
    );

class ArrivalAlertSheet extends ConsumerWidget {
  const ArrivalAlertSheet({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final alert = ref.watch(arrivalAlertProvider);
    final hasBus = ref.watch(arrivalAlertHasBusProvider);
    final minutes = ref.watch(arrivalAlertPolicyProvider).thresholdMinutes;
    final title = TextStyle(
      fontFamily: MiBusTypography.titleFontFamily,
      fontWeight: FontWeight.w700,
      fontSize: 20,
    );
    const body = TextStyle(fontSize: 14, color: MiBusColors.label);
    return SafeArea(
      child: SingleChildScrollView(
        key: const ValueKey('alert-sheet'),
        padding: const EdgeInsets.fromLTRB(20, 0, 20, 20),
        child: alert == null
            ? Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text('Avisos de llegada', style: title),
                  const SizedBox(height: 8),
                  Text(
                    'No tienes un aviso activo. Abre una línea y toca «Avisarme cuando falten $minutes min».',
                    style: body,
                  ),
                ],
              )
            : Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text('Aviso activo', style: title),
                  const SizedBox(height: 8),
                  Text(
                    alert.title,
                    key: const ValueKey('alert-sheet-line'),
                    style: const TextStyle(
                      fontSize: 16,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    'Te avisaremos cuando el próximo bus esté a $minutes min. '
                    'El aviso vence a las ${formatLaPazHourMinute(alert.expiresAt)}.',
                    style: body,
                  ),
                  const SizedBox(height: 4),
                  Text(
                    alertTrackingText(hasBus: hasBus),
                    key: const ValueKey('alert-sheet-tracking'),
                    style: body,
                  ),
                  const SizedBox(height: 16),
                  FilledButton.icon(
                    key: const ValueKey('alert-sheet-open'),
                    onPressed: () {
                      final router = GoRouter.of(context);
                      Navigator.of(context).pop();
                      unawaited(
                        router.push(
                          AppRoutes.lineDetail(alert.lineId, alert.direction),
                        ),
                      );
                    },
                    icon: const Icon(Icons.directions_bus_outlined),
                    label: const Text('Ver la línea'),
                  ),
                  const SizedBox(height: 8),
                  OutlinedButton.icon(
                    key: const ValueKey('alert-sheet-cancel'),
                    onPressed: () {
                      Navigator.of(context).pop();
                      unawaited(
                        ref.read(arrivalAlertProvider.notifier).cancel(),
                      );
                    },
                    icon: const Icon(Icons.notifications_off_outlined),
                    label: const Text('Cancelar aviso'),
                  ),
                ],
              ),
      ),
    );
  }
}
