import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'theme.dart';

enum BannerTone { danger, warning, info }

class MessageBanner extends StatelessWidget {
  const MessageBanner({
    super.key,
    required this.message,
    this.tone = BannerTone.danger,
    this.actionLabel,
    this.onAction,
    this.actionKey,
  });

  final String message;

  final BannerTone tone;

  final String? actionLabel;

  final VoidCallback? onAction;

  final Key? actionKey;

  @override
  Widget build(BuildContext context) {
    final (background, foreground, border) = switch (tone) {
      BannerTone.danger => (
        MiBusColors.dangerBackground,
        MiBusColors.dangerText,
        MiBusColors.dangerBorder,
      ),
      BannerTone.warning => (
        MiBusColors.warningBackground,
        MiBusColors.warningText,
        MiBusColors.warningBackground,
      ),
      BannerTone.info => (
        MiBusColors.primarySoft,
        MiBusColors.primaryDark,
        MiBusColors.primarySoft,
      ),
    };
    return Semantics(
      liveRegion: true,
      child: Container(
        width: double.infinity,
        padding: const EdgeInsets.all(14),
        decoration: BoxDecoration(
          color: background,
          border: Border.all(color: border),
          borderRadius: BorderRadius.circular(14),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              message,
              style: TextStyle(
                fontSize: 16,
                fontWeight: FontWeight.w600,
                color: foreground,
              ),
            ),
            if (actionLabel case final label?) ...[
              const SizedBox(height: 10),
              Align(
                alignment: Alignment.centerRight,
                child: OutlinedButton(
                  key: actionKey,
                  onPressed: onAction,
                  style: OutlinedButton.styleFrom(
                    foregroundColor: foreground,
                    side: BorderSide(color: foreground),
                  ),
                  child: Text(label),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class PrimaryActionButton extends StatelessWidget {
  const PrimaryActionButton({
    super.key,
    required this.label,
    required this.onPressed,
    this.busy = false,
    this.icon,
  });

  final String label;

  final VoidCallback? onPressed;

  final bool busy;

  final IconData? icon;

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      height: ChoferSizes.primaryAction,
      width: double.infinity,
      child: FilledButton(
        onPressed: busy ? null : onPressed,
        style: FilledButton.styleFrom(
          shape: const RoundedRectangleBorder(
            borderRadius: BorderRadius.all(Radius.circular(20)),
          ),
          textStyle: MiBusTypography.title.copyWith(fontSize: 24),
        ),
        child: busy
            ? const SizedBox.square(
                dimension: 28,
                child: CircularProgressIndicator(
                  strokeWidth: 3,
                  color: Colors.white,
                ),
              )
            : Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  if (icon case final icon?) ...[
                    Icon(icon, size: 28),
                    const SizedBox(width: 12),
                  ],
                  Flexible(child: Text(label, textAlign: TextAlign.center)),
                ],
              ),
      ),
    );
  }
}

class FillScrollView extends StatelessWidget {
  const FillScrollView({
    super.key,
    required this.child,
    this.padding = EdgeInsets.zero,
    this.physics,
  });

  final Widget child;

  final EdgeInsets padding;

  final ScrollPhysics? physics;

  @override
  Widget build(BuildContext context) {
    return LayoutBuilder(
      builder: (context, constraints) {
        final minHeight = constraints.maxHeight - padding.vertical;
        return SingleChildScrollView(
          physics: physics,
          padding: padding,
          child: ConstrainedBox(
            constraints: BoxConstraints(
              minHeight: minHeight > 0 ? minHeight : 0,
            ),
            child: IntrinsicHeight(child: child),
          ),
        );
      },
    );
  }
}

class SquareIconButton extends StatelessWidget {
  const SquareIconButton({
    super.key,
    required this.icon,
    required this.tooltip,
    required this.onPressed,
  });

  final IconData icon;

  final String tooltip;

  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    return SizedBox.square(
      dimension: ChoferSizes.minTouch,
      child: IconButton(
        tooltip: tooltip,
        onPressed: onPressed,
        iconSize: 28,
        style: IconButton.styleFrom(
          backgroundColor: MiBusColors.surface,
          foregroundColor: MiBusColors.ink,
          side: const BorderSide(color: MiBusColors.border),
          shape: const RoundedRectangleBorder(
            borderRadius: BorderRadius.all(Radius.circular(14)),
          ),
          minimumSize: const Size.square(ChoferSizes.minTouch),
        ),
        icon: Icon(icon),
      ),
    );
  }
}

class ScreenHeader extends StatelessWidget {
  const ScreenHeader({super.key, required this.title, this.onBack});

  final String title;

  final VoidCallback? onBack;

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        SquareIconButton(
          key: const ValueKey('screen-back'),
          icon: Icons.arrow_back,
          tooltip: 'Volver',
          onPressed: onBack ?? () => Navigator.of(context).maybePop(),
        ),
        const SizedBox(width: 12),
        Expanded(
          child: Text(
            title,
            style: Theme.of(context).textTheme.headlineMedium
                ?.copyWith(fontSize: 26),
          ),
        ),
      ],
    );
  }
}

class SectionCard extends StatelessWidget {
  const SectionCard({
    super.key,
    required this.child,
    this.padding = const EdgeInsets.all(18),
  });

  final Widget child;

  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) {
    return Card(
      child: Padding(padding: padding, child: child),
    );
  }
}

Future<bool> showConfirmDialog(
  BuildContext context, {
  required String title,
  required String message,
  required String confirmLabel,
  String cancelLabel = 'Cancelar',
  bool destructive = false,
}) async {
  final confirmed = await showDialog<bool>(
    context: context,
    builder: (context) {
      final colors = Theme.of(context).colorScheme;
      return AlertDialog(
        title: Text(title),
        content: Text(message, style: const TextStyle(fontSize: 18)),
        actionsPadding: const EdgeInsets.fromLTRB(20, 0, 20, 20),
        actions: [
          Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              FilledButton(
                key: const ValueKey('confirm-accept'),
                style: destructive
                    ? FilledButton.styleFrom(
                        backgroundColor: colors.error,
                        foregroundColor: colors.onError,
                      )
                    : null,
                onPressed: () => Navigator.of(context).pop(true),
                child: Text(confirmLabel, textAlign: TextAlign.center),
              ),
              const SizedBox(height: 12),
              OutlinedButton(
                key: const ValueKey('confirm-cancel'),
                onPressed: () => Navigator.of(context).pop(false),
                child: Text(cancelLabel, textAlign: TextAlign.center),
              ),
            ],
          ),
        ],
      );
    },
  );
  return confirmed ?? false;
}

void showMessage(BuildContext context, String message) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(
      SnackBar(
        content: Text(message, style: const TextStyle(fontSize: 17)),
        behavior: SnackBarBehavior.floating,
        duration: const Duration(seconds: 6),
      ),
    );
}
