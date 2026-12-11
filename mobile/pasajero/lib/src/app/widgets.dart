import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../map/bus_geojson.dart';

Color lineColor(String? hex) => colorFromHex(hex) ?? MiBusColors.primary;

class LineBadge extends StatelessWidget {
  const LineBadge({
    super.key,
    required this.code,
    required this.color,
    this.size = 52,
    this.inverted = false,
  });

  final String code;

  final Color color;

  final double size;

  final bool inverted;

  @override
  Widget build(BuildContext context) {
    return Container(
      width: size,
      height: size,
      alignment: Alignment.center,
      decoration: BoxDecoration(
        color: inverted ? MiBusColors.surface : color,
        borderRadius: BorderRadius.circular(12),
      ),
      padding: const EdgeInsets.symmetric(horizontal: 4),
      child: FittedBox(
        fit: BoxFit.scaleDown,
        child: Text(
          code,
          style: TextStyle(
            fontFamily: MiBusTypography.titleFontFamily,
            fontWeight: FontWeight.w700,
            fontSize: 20,
            color: inverted ? color : Colors.white,
          ),
        ),
      ),
    );
  }
}

class OccupancyPill extends StatelessWidget {
  const OccupancyPill({super.key, required this.occupancy, this.muted = false});

  final Occupancy? occupancy;

  final bool muted;

  @override
  Widget build(BuildContext context) {
    final value = occupancy;
    final colors = value == null || muted ? null : OccupancyColors.of(value);
    final text = value?.label ?? 'Sin dato';
    return Semantics(
      label: 'Ocupación: $text',
      excludeSemantics: true,
      child: DecoratedBox(
        decoration: BoxDecoration(
          color: colors?.background ?? MiBusColors.divider,
          borderRadius: BorderRadius.circular(8),
        ),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
          child: Text(
            text,
            style: TextStyle(
              fontSize: 12,
              fontWeight: FontWeight.w600,
              color: colors?.text ?? MiBusColors.muted,
            ),
          ),
        ),
      ),
    );
  }
}

enum NoticeTone { info, warning, danger }

class NoticeBanner extends StatelessWidget {
  const NoticeBanner({
    super.key,
    required this.text,
    this.tone = NoticeTone.info,
    this.icon,
    this.action,
  });

  final String text;

  final NoticeTone tone;

  final IconData? icon;

  final Widget? action;

  @override
  Widget build(BuildContext context) {
    final (background, foreground) = switch (tone) {
      NoticeTone.info => (MiBusColors.primarySoft, MiBusColors.primaryDark),
      NoticeTone.warning => (
        MiBusColors.warningBackground,
        MiBusColors.warningText,
      ),
      NoticeTone.danger => (
        MiBusColors.dangerBackground,
        MiBusColors.dangerText,
      ),
    };
    return DecoratedBox(
      decoration: BoxDecoration(
        color: background,
        borderRadius: BorderRadius.circular(12),
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
        child: Row(
          children: [
            Icon(icon ?? Icons.info_outline, size: 20, color: foreground),
            const SizedBox(width: 10),
            Expanded(
              child: Text(
                text,
                style: TextStyle(fontSize: 13, color: foreground),
              ),
            ),
            ?action,
          ],
        ),
      ),
    );
  }
}
