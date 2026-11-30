import 'dart:async';

import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'pasajero_poc_controller.dart';

/// The passenger's proof of concept screen (Hito 1).
///
/// Shows the buses of line 105 in the selected direction with the age of
/// their last position, the connection state, the reconnection count and
/// an event log.
class PocScreen extends StatefulWidget {
  /// Creates the screen.
  const PocScreen({super.key, required this.controller});

  /// The state and actions of the screen.
  final PasajeroPocController controller;

  @override
  State<PocScreen> createState() => _PocScreenState();
}

class _PocScreenState extends State<PocScreen> {
  late final AppLifecycleListener _lifecycle;
  Timer? _ticker;

  @override
  void initState() {
    super.initState();
    unawaited(widget.controller.start());
    _startTicker();
    _lifecycle = AppLifecycleListener(
      onShow: () {
        _startTicker();
        unawaited(widget.controller.onForeground());
      },
      onHide: () {
        _ticker?.cancel();
        _ticker = null;
        widget.controller.onBackground();
      },
    );
  }

  /// Refreshes the "hace N s" ages once per second while visible.
  void _startTicker() {
    _ticker ??= Timer.periodic(const Duration(seconds: 1), (_) {
      if (mounted) setState(() {});
    });
  }

  @override
  void dispose() {
    _ticker?.cancel();
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('MiBus · PoC')),
      body: ListenableBuilder(
        listenable: widget.controller,
        builder: (context, _) {
          final controller = widget.controller;
          final buses = controller.buses;
          return Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
                child: SegmentedButton<Direction>(
                  segments: [
                    for (final direction in Direction.values)
                      ButtonSegment(
                        value: direction,
                        label: Text('Línea 105 · ${direction.label}'),
                      ),
                  ],
                  selected: {controller.direction},
                  onSelectionChanged: (selection) =>
                      unawaited(controller.selectDirection(selection.single)),
                ),
              ),
              _ConnectionBar(
                status: controller.status,
                reconnects: controller.reconnectCount,
              ),
              const Divider(height: 1),
              Expanded(
                flex: 3,
                child: buses.isEmpty
                    ? const Center(child: Text('Sin buses en este sentido'))
                    : ListView.builder(
                        itemCount: buses.length,
                        itemBuilder: (context, index) {
                          final bus = buses[index];
                          return ListTile(
                            leading: const Icon(Icons.directions_bus),
                            title: Text(busLabel(bus.busId)),
                            subtitle: Text(
                              '${bus.lat.toStringAsFixed(5)}, '
                              '${bus.lng.toStringAsFixed(5)}',
                            ),
                            trailing: Text(
                              formatAge(controller.ageOf(bus)),
                              style: Theme.of(context).textTheme.titleMedium,
                            ),
                          );
                        },
                      ),
              ),
              const Divider(height: 1),
              Padding(
                padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
                child: Text(
                  'Eventos',
                  style: Theme.of(context).textTheme.titleSmall,
                ),
              ),
              Expanded(
                flex: 2,
                child: ListView.builder(
                  itemCount: controller.log.length,
                  itemBuilder: (context, index) {
                    final entry = controller.log[index];
                    return Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 16,
                        vertical: 2,
                      ),
                      child: Text(
                        '${formatLaPazTime(entry.at)}  ${entry.message}',
                        style: Theme.of(context).textTheme.bodySmall,
                      ),
                    );
                  },
                ),
              ),
            ],
          );
        },
      ),
    );
  }
}

class _ConnectionBar extends StatelessWidget {
  const _ConnectionBar({required this.status, required this.reconnects});

  final LiveFeedStatus status;
  final int reconnects;

  @override
  Widget build(BuildContext context) {
    final colors = Theme.of(context).colorScheme;
    final color = switch (status) {
      LiveFeedStatus.connected => Colors.green.shade700,
      LiveFeedStatus.connecting ||
      LiveFeedStatus.reconnecting => Colors.orange.shade800,
      LiveFeedStatus.disconnected => colors.error,
    };
    return Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
      child: Row(
        children: [
          Icon(Icons.circle, size: 12, color: color),
          const SizedBox(width: 8),
          Expanded(child: Text(status.label)),
          Text('Reconexiones: $reconnects'),
        ],
      ),
    );
  }
}
