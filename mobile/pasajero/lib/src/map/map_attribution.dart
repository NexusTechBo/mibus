import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

class MapAttribution extends StatelessWidget {
  const MapAttribution({super.key, required this.text});

  final String text;

  @override
  Widget build(BuildContext context) {
    return ColoredBox(
      key: const ValueKey('map-attribution'),
      color: MiBusColors.surface.withValues(alpha: 0.85),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
        child: Text(
          text,
          style: const TextStyle(fontSize: 10, color: MiBusColors.label),
        ),
      ),
    );
  }
}
