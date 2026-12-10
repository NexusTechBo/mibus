import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'bus_map_view.dart';
import 'map_config.dart';
import 'simulated_fleet.dart';

class MapScreen extends ConsumerWidget {
  const MapScreen({
    super.key,
    this.config = BusMapConfig.cochabamba,
    this.showSimulationBadge = !kReleaseMode,
  });

  final BusMapConfig config;

  final bool showSimulationBadge;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final buses = ref.watch(simulatedBusesProvider);
    final mapView = ref.watch(busMapViewProvider);
    return Scaffold(
      body: Stack(
        children: [
          Positioned.fill(
            child: mapView.build(
              key: const ValueKey('bus-map'),
              config: config,
              buses: buses,
            ),
          ),
          if (showSimulationBadge)
            SafeArea(
              child: Align(
                alignment: Alignment.topCenter,
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: _SimulationBadge(count: buses.length),
                ),
              ),
            ),
          Positioned(
            left: 0,
            bottom: 0,
            child: MapAttribution(text: config.attribution),
          ),
        ],
      ),
    );
  }
}

class _SimulationBadge extends StatelessWidget {
  const _SimulationBadge({required this.count});

  final int count;

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      key: const ValueKey('simulation-badge'),
      decoration: BoxDecoration(
        color: MiBusColors.surface,
        borderRadius: BorderRadius.circular(8),
        border: Border.all(color: MiBusColors.border),
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
        child: Text(
          'Prueba del mapa · $count buses simulados',
          style: Theme.of(context).textTheme.labelLarge,
        ),
      ),
    );
  }
}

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
