import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/routes.dart';
import '../app/theme.dart';
import '../app/widgets.dart';
import '../auth/logout_dialog.dart';
import 'manufacturer_guide.dart';
import 'permission_flow.dart';
import 'permission_gateway.dart';
import 'permission_providers.dart';

class PermissionsScreen extends ConsumerStatefulWidget {
  const PermissionsScreen({super.key});

  @override
  ConsumerState<PermissionsScreen> createState() => _PermissionsScreenState();
}

class _PermissionsScreenState extends ConsumerState<PermissionsScreen> {
  final Set<PermissionStep> _handled = {};
  bool _busy = false;
  String? _notice;
  bool _completing = false;
  bool _leaving = false;

  Future<void> _perform(
    PermissionStep step, {
    required bool markHandled,
  }) async {
    if (_busy) return;
    setState(() {
      _busy = true;
      _notice = null;
    });
    try {
      final summary = await ref
          .read(permissionSummaryProvider.notifier)
          .perform(step);
      if (!mounted) return;
      setState(() {
        if (markHandled) _handled.add(step);
        _notice = _noticeAfter(step, summary);
      });
    } on Exception {
      if (!mounted) return;
      setState(
        () => _notice = 'No se pudo abrir el permiso. Intenta de nuevo.',
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  void _skip(PermissionStep step) => setState(() {
    _handled.add(step);
    _notice = null;
  });

  String? _noticeAfter(PermissionStep step, PermissionSummary summary) =>
      switch (step) {
        PermissionStep.location when !summary.location.allowsTracking =>
          'Sin permiso de ubicación MiBus no puede compartir tu recorrido.',
        PermissionStep.preciseLocation when summary.preciseLocation == false =>
          'La ubicación sigue en «aproximada». Actívala como «precisa» para '
              'continuar.',
        _ => null,
      };

  void _completeOnboarding() {
    if (_completing) return;
    _completing = true;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      ref.read(onboardingProvider.notifier).complete();
      _leave();
    });
  }

  void _leaveAfterFrame() {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) _leave();
    });
  }

  void _leave() {
    if (_leaving) return;
    final router = GoRouter.maybeOf(context);
    if (router == null) return;
    _leaving = true;
    if (router.canPop()) {
      router.pop();
    } else {
      router.go(AppRoutes.startShift);
    }
  }

  @override
  Widget build(BuildContext context) {
    final summary = ref.watch(permissionSummaryProvider);
    final onboarded = ref.watch(onboardingProvider);
    final value = summary.value;
    final router = GoRouter.maybeOf(context);
    return Scaffold(
      body: SafeArea(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            _TopBar(
              onBack: router != null && router.canPop() ? router.pop : null,
              onLogout: () => confirmLogout(context, ref),
            ),
            Expanded(
              child: value != null
                  ? _buildStep(context, value, onboarded)
                  : summary.hasError
                  ? _CheckFailed(
                      onRetry: () => ref
                          .read(permissionSummaryProvider.notifier)
                          .refresh(),
                    )
                  : const Center(child: CircularProgressIndicator()),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildStep(
    BuildContext context,
    PermissionSummary summary,
    bool onboarded,
  ) {
    final step = ref
        .read(permissionFlowProvider)
        .nextStep(summary, onboardingCompleted: onboarded, handled: _handled);
    if (step == null) {
      if (onboarded) {
        _leaveAfterFrame();
      } else {
        _completeOnboarding();
      }
      return const Center(child: CircularProgressIndicator());
    }
    final content = _StepContent.of(
      step,
      summary: summary,
      guide: ref.watch(manufacturerGuideProvider),
    );
    return _StepLayout(
      key: ValueKey('permission-step-${step.name}'),
      content: content,
      notice: _notice,
      busy: _busy,
      onPrimary: () => switch (step) {
        PermissionStep.manufacturerSettings ||
        PermissionStep.forceStopWarning => _skip(step),
        _ => _perform(step, markHandled: !step.required),
      },
      onOpenSettings: step == PermissionStep.manufacturerSettings
          ? () => _perform(step, markHandled: false)
          : null,
      onSkip:
          step.required ||
              step == PermissionStep.manufacturerSettings ||
              step == PermissionStep.forceStopWarning
          ? null
          : () => _skip(step),
    );
  }
}

final class _StepContent {
  const _StepContent({
    required this.icon,
    required this.title,
    required this.explanation,
    required this.primaryLabel,
    this.bullets = const [],
  });

  factory _StepContent.of(
    PermissionStep step, {
    required PermissionSummary summary,
    required ManufacturerGuide guide,
  }) => switch (step) {
    PermissionStep.location
        when summary.location == LocationAccess.deniedForever =>
      const _StepContent(
        icon: Icons.location_off_outlined,
        title: 'Activa tu ubicación',
        explanation:
            'La ubicación de MiBus está bloqueada. Toca «Abrir ajustes», entra '
            'a «Permisos» → «Ubicación», elige «Permitir solo con la app en '
            'uso» y activa «Usar ubicación precisa».',
        primaryLabel: 'Abrir ajustes',
      ),
    PermissionStep.location => const _StepContent(
      icon: Icons.location_on_outlined,
      title: 'Tu ubicación',
      explanation:
          'MiBus muestra a los pasajeros dónde está tu bus. Tu ubicación solo '
          'se comparte mientras tu turno está activo.\n\nEn el siguiente aviso '
          'elige «Mientras la app está en uso» y deja marcada la ubicación '
          '«Precisa».',
      primaryLabel: 'Continuar',
    ),
    PermissionStep.preciseLocation => const _StepContent(
      icon: Icons.my_location,
      title: 'Ubicación precisa',
      explanation:
          'Elegiste la ubicación aproximada. Con ella el GPS se equivoca por '
          'cientos de metros y los pasajeros no verían bien tu bus.\n\nToca '
          '«Continuar» y elige «Precisa». Si no aparece el aviso, en los '
          'ajustes de MiBus entra a «Ubicación» y activa «Usar ubicación '
          'precisa».',
      primaryLabel: 'Continuar',
    ),
    PermissionStep.notifications => const _StepContent(
      icon: Icons.notifications_outlined,
      title: 'Notificaciones',
      explanation:
          'Mientras compartes tu ubicación verás un aviso fijo de MiBus. Así '
          'sabes que está funcionando aunque la pantalla esté apagada.',
      primaryLabel: 'Continuar',
    ),
    PermissionStep.batteryOptimization => const _StepContent(
      icon: Icons.battery_charging_full,
      title: 'Batería',
      explanation:
          'Algunos celulares cierran las apps para ahorrar batería. Permite '
          'que MiBus funcione sin restricciones para que tu ubicación se siga '
          'enviando con la pantalla apagada.',
      primaryLabel: 'Continuar',
    ),
    PermissionStep.manufacturerSettings => _StepContent(
      icon: Icons.settings_outlined,
      title: guide.title,
      explanation:
          'Tu celular tiene su propio ahorro de batería que puede cerrar '
          'MiBus. Revisa esto en los ajustes:',
      bullets: guide.steps,
      primaryLabel: 'Continuar',
    ),
    PermissionStep.forceStopWarning => const _StepContent(
      icon: Icons.block,
      title: 'No detengas MiBus',
      explanation:
          'Durante el turno no uses «Forzar detención» ni cierres MiBus desde '
          'las apps recientes o con limpiadores de memoria. Si lo haces, los '
          'pasajeros dejan de ver tu bus.\n\nPara terminar, usa siempre el '
          'botón «Terminar» de MiBus.',
      primaryLabel: 'Entendido',
    ),
  };

  final IconData icon;

  final String title;

  final String explanation;

  final List<String> bullets;

  final String primaryLabel;
}

class _StepLayout extends StatelessWidget {
  const _StepLayout({
    super.key,
    required this.content,
    required this.notice,
    required this.busy,
    required this.onPrimary,
    this.onOpenSettings,
    this.onSkip,
  });

  final _StepContent content;

  final String? notice;

  final bool busy;

  final VoidCallback onPrimary;

  final VoidCallback? onOpenSettings;

  final VoidCallback? onSkip;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Expanded(
          child: ListView(
            padding: const EdgeInsets.fromLTRB(24, 8, 24, 16),
            children: [
              Align(
                alignment: Alignment.centerLeft,
                child: Container(
                  width: 72,
                  height: 72,
                  decoration: BoxDecoration(
                    color: MiBusColors.primarySoft,
                    borderRadius: BorderRadius.circular(20),
                  ),
                  child: Icon(
                    content.icon,
                    size: 40,
                    color: MiBusColors.primaryDark,
                  ),
                ),
              ),
              const SizedBox(height: 24),
              Text(content.title, style: textTheme.headlineMedium),
              const SizedBox(height: 12),
              Text(content.explanation, style: textTheme.bodyLarge),
              for (final (index, bullet) in content.bullets.indexed) ...[
                const SizedBox(height: 14),
                Row(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    SizedBox(
                      width: 32,
                      child: Text(
                        '${index + 1}.',
                        style: textTheme.bodyLarge?.copyWith(
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                    ),
                    Expanded(child: Text(bullet, style: textTheme.bodyLarge)),
                  ],
                ),
              ],
              if (notice case final notice?) ...[
                const SizedBox(height: 20),
                MessageBanner(message: notice, tone: BannerTone.warning),
              ],
            ],
          ),
        ),
        Padding(
          padding: const EdgeInsets.fromLTRB(24, 8, 24, 24),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              if (onOpenSettings case final open?) ...[
                OutlinedButton(
                  key: const ValueKey('permission-open-settings'),
                  onPressed: busy ? null : open,
                  child: const Text('Abrir ajustes de la app'),
                ),
                const SizedBox(height: 12),
              ],
              PrimaryActionButton(
                key: const ValueKey('permission-continue'),
                label: content.primaryLabel,
                busy: busy,
                onPressed: onPrimary,
              ),
              if (onSkip case final skip?) ...[
                const SizedBox(height: 8),
                SizedBox(
                  height: ChoferSizes.minTouch,
                  child: TextButton(
                    key: const ValueKey('permission-skip'),
                    onPressed: busy ? null : skip,
                    child: const Text('Ahora no'),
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

class _TopBar extends StatelessWidget {
  const _TopBar({required this.onBack, required this.onLogout});

  final VoidCallback? onBack;

  final VoidCallback onLogout;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.fromLTRB(8, 8, 8, 0),
      child: Row(
        children: [
          if (onBack case final back?)
            IconButton(
              key: const ValueKey('permission-back'),
              tooltip: 'Volver',
              iconSize: 28,
              constraints: const BoxConstraints.tightFor(
                width: ChoferSizes.minTouch,
                height: ChoferSizes.minTouch,
              ),
              onPressed: back,
              icon: const Icon(Icons.arrow_back),
            ),
          const Spacer(),
          TextButton(
            key: const ValueKey('permission-logout'),
            onPressed: onLogout,
            child: const Text('Cerrar sesión'),
          ),
        ],
      ),
    );
  }
}

class _CheckFailed extends StatelessWidget {
  const _CheckFailed({required this.onRetry});

  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.all(24),
      child: Column(
        mainAxisAlignment: MainAxisAlignment.center,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const MessageBanner(
            message: 'No se pudieron revisar los permisos del celular.',
            tone: BannerTone.warning,
          ),
          const SizedBox(height: 16),
          PrimaryActionButton(label: 'Reintentar', onPressed: onRetry),
        ],
      ),
    );
  }
}
