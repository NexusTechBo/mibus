import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../app/routes.dart';
import '../app/widgets.dart';
import 'permission_providers.dart';

class MissingPermissionsBanner extends ConsumerWidget {
  const MissingPermissionsBanner({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final summary = ref.watch(permissionSummaryProvider).value;
    if (summary == null || summary.hasRequiredPermissions) {
      return const SizedBox.shrink();
    }
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        MessageBanner(
          message: summary.blockingReason ?? 'Falta un permiso de MiBus.',
          tone: BannerTone.warning,
        ),
        const SizedBox(height: 12),
        OutlinedButton(
          key: const ValueKey('review-permissions'),
          onPressed: () => context.push(AppRoutes.permissions),
          child: const Text('Revisar permisos'),
        ),
      ],
    );
  }
}
