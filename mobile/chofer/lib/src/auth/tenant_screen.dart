import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/routes.dart';
import '../app/theme.dart';
import '../app/widgets.dart';
import 'auth_controller.dart';
import 'login_controller.dart';

class TenantScreen extends ConsumerStatefulWidget {
  const TenantScreen({super.key});

  @override
  ConsumerState<TenantScreen> createState() => _TenantScreenState();
}

class _TenantScreenState extends ConsumerState<TenantScreen> {
  String? _choosing;

  Future<void> _choose(PendingTenantSelection pending, String slug) async {
    setState(() => _choosing = slug);
    await ref
        .read(loginControllerProvider.notifier)
        .submit(ci: pending.ci, pin: pending.pin, tenantSlug: slug);
    if (mounted) setState(() => _choosing = null);
  }

  void _back() {
    final pending = ref.read(pendingTenantSelectionProvider.notifier);
    context.go(AppRoutes.login);
    pending.clear();
  }

  @override
  Widget build(BuildContext context) {
    final pending = ref.watch(pendingTenantSelectionProvider);
    final form = ref.watch(loginControllerProvider);
    final textTheme = Theme.of(context).textTheme;
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) _back();
      },
      child: Scaffold(
        appBar: AppBar(
          leading: IconButton(
            tooltip: 'Volver',
            iconSize: 28,
            constraints: const BoxConstraints(
              minWidth: ChoferSizes.minTouch,
              minHeight: ChoferSizes.minTouch,
            ),
            onPressed: _back,
            icon: const Icon(Icons.arrow_back),
          ),
          title: const Text('Elige tu central'),
        ),
        body: SafeArea(
          child: pending == null
              ? const SizedBox.shrink()
              : ListView(
                  padding: const EdgeInsets.fromLTRB(20, 8, 20, 24),
                  children: [
                    Text(
                      'Tu CI ${pending.ci} está en más de una central. '
                      '¿Con cuál trabajas hoy?',
                      style: textTheme.bodyLarge,
                    ),
                    const SizedBox(height: 16),
                    for (final tenant in pending.tenants)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 10),
                        child: _TenantTile(
                          tenant: tenant,
                          busy: _choosing == tenant.slug,
                          onTap: form.busy
                              ? null
                              : () => _choose(pending, tenant.slug),
                        ),
                      ),
                    if (form.error case final error?) ...[
                      const SizedBox(height: 8),
                      MessageBanner(message: error),
                    ],
                  ],
                ),
        ),
      ),
    );
  }
}

class _TenantTile extends StatelessWidget {
  const _TenantTile({
    required this.tenant,
    required this.busy,
    required this.onTap,
  });

  final DriverTenantOption tenant;

  final bool busy;

  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    return Material(
      color: MiBusColors.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: const BorderSide(color: MiBusColors.border),
      ),
      child: InkWell(
        key: ValueKey('tenant-${tenant.slug}'),
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
        child: ConstrainedBox(
          constraints: const BoxConstraints(minHeight: 72),
          child: Padding(
            padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 12),
            child: Row(
              children: [
                const Icon(Icons.apartment_outlined, size: 28),
                const SizedBox(width: 14),
                Expanded(
                  child: Text(
                    tenant.name,
                    style: const TextStyle(
                      fontSize: 19,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                if (busy)
                  const SizedBox.square(
                    dimension: 24,
                    child: CircularProgressIndicator(strokeWidth: 3),
                  )
                else
                  const Icon(Icons.chevron_right, size: 28),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
