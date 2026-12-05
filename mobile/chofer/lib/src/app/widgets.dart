import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'theme.dart';

enum BannerTone { danger, warning, info }

class MessageBanner extends StatelessWidget {
  const MessageBanner({
    super.key,
    required this.message,
    this.tone = BannerTone.danger,
  });

  final String message;

  final BannerTone tone;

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
        child: Text(
          message,
          style: TextStyle(
            fontSize: 16,
            fontWeight: FontWeight.w600,
            color: foreground,
          ),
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
