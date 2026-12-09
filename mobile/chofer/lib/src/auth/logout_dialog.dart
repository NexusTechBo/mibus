import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'auth_controller.dart';

String logoutWarning(int pending) => switch (pending) {
  0 => 'Para volver a entrar necesitarás tu CI y tu PIN.',
  1 =>
    'Para volver a entrar necesitarás tu CI y tu PIN.\n\n'
        'Queda 1 posición sin enviar en este celular y se borrará.',
  _ =>
    'Para volver a entrar necesitarás tu CI y tu PIN.\n\n'
        'Quedan $pending posiciones sin enviar en este celular y se borrarán.',
};

Future<void> confirmLogout(BuildContext context, WidgetRef ref) async {
  final pending = ref.read(pendingPositionsProvider);
  final confirmed = await showDialog<bool>(
    context: context,
    builder: (context) => AlertDialog(
      title: const Text('¿Cerrar sesión?'),
      content: Text(
        logoutWarning(pending),
        key: const ValueKey('logout-warning'),
        style: const TextStyle(fontSize: 18),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.of(context).pop(false),
          child: const Text('Cancelar'),
        ),
        FilledButton(
          key: const ValueKey('logout-confirm'),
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
