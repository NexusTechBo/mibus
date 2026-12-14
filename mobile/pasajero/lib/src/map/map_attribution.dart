import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

class MapAttribution extends StatelessWidget {
  const MapAttribution({super.key, required this.text, this.onTap});

  final String text;

  final VoidCallback? onTap;

  @override
  Widget build(BuildContext context) {
    final label = Padding(
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
      child: Text(
        text,
        style: const TextStyle(fontSize: 10, color: MiBusColors.label),
      ),
    );
    return Material(
      key: const ValueKey('map-attribution'),
      color: Colors.white.withValues(alpha: 0.6),
      borderRadius: BorderRadius.circular(6),
      clipBehavior: Clip.antiAlias,
      child: onTap == null
          ? label
          : Semantics(
              button: true,
              label: 'Atribución del mapa: $text. Abre Acerca de.',
              onTap: onTap,
              excludeSemantics: true,
              child: InkWell(onTap: onTap, child: label),
            ),
    );
  }
}
