import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

import 'live_line_provider.dart';

sealed class RouteStop {
  const RouteStop(this.progressM);

  final int progressM;
}

final class LandmarkStop extends RouteStop {
  const LandmarkStop(this.name, super.progressM, {this.position = ''});

  final String name;

  final String position;
}

final class PassengerStop extends RouteStop {
  const PassengerStop(super.progressM);
}

final class StripRow {
  const StripRow(this.stop, this.buses);

  final RouteStop stop;

  final List<LiveBusView> buses;
}

List<StripRow> buildRouteStrip(
  api.PublicRouteResponse route, {
  int? passengerProgressM,
  List<LiveBusView> buses = const [],
}) {
  final landmarks = [...route.landmarks]
    ..sort((a, b) => a.progressM.compareTo(b.progressM));
  final stops = <RouteStop>[
    for (final (index, landmark) in landmarks.indexed)
      LandmarkStop(
        landmark.name,
        landmark.progressM,
        position: index == 0
            ? 'inicio'
            : index == landmarks.length - 1
            ? 'final'
            : '',
      ),
  ];
  if (passengerProgressM != null) {
    final at = stops.indexWhere((stop) => stop.progressM > passengerProgressM);
    stops.insert(at < 0 ? stops.length : at, PassengerStop(passengerProgressM));
  }
  final grouped = [for (final _ in stops) <LiveBusView>[]];
  for (final view in buses) {
    final progress = view.bus.progressM;
    if (progress == null || stops.isEmpty) continue;
    final routeId = view.bus.routeId;
    if (routeId != null && routeId != route.id) continue;
    var index = 0;
    for (var i = 0; i < stops.length; i++) {
      if (stops[i].progressM <= progress) index = i;
    }
    grouped[index].add(view);
  }
  return [
    for (final (index, stop) in stops.indexed) StripRow(stop, grouped[index]),
  ];
}

class RouteStrip extends StatelessWidget {
  const RouteStrip({
    super.key,
    required this.route,
    this.passengerProgressM,
    this.buses = const [],
  });

  final api.PublicRouteResponse? route;

  final int? passengerProgressM;

  final List<LiveBusView> buses;

  @override
  Widget build(BuildContext context) {
    final route = this.route;
    final rows = route == null
        ? const <StripRow>[]
        : buildRouteStrip(
            route,
            passengerProgressM: passengerProgressM,
            buses: buses,
          );
    return Container(
      key: const ValueKey('route-strip'),
      padding: const EdgeInsets.fromLTRB(16, 14, 16, 6),
      decoration: BoxDecoration(
        color: MiBusColors.surface,
        border: Border.all(color: MiBusColors.border),
        borderRadius: BorderRadius.circular(16),
      ),
      child: rows.isEmpty
          ? const Padding(
              padding: EdgeInsets.only(bottom: 8),
              child: Text(
                'Este sentido todavía no tiene un recorrido publicado.',
              ),
            )
          : Column(
              children: [
                for (final (index, row) in rows.indexed)
                  _StripRowView(row: row, last: index == rows.length - 1),
              ],
            ),
    );
  }
}

class _StripRowView extends StatelessWidget {
  const _StripRowView({required this.row, required this.last});

  final StripRow row;

  final bool last;

  @override
  Widget build(BuildContext context) {
    final stop = row.stop;
    final isPassenger = stop is PassengerStop;
    final label = switch (stop) {
      PassengerStop() => 'Tú',
      LandmarkStop(:final name, :final position) =>
        position.isEmpty ? name : '$name ($position)',
    };
    return IntrinsicHeight(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          SizedBox(
            width: 16,
            child: Column(
              children: [
                Container(
                  width: isPassenger ? 14 : 12,
                  height: isPassenger ? 14 : 12,
                  decoration: BoxDecoration(
                    shape: BoxShape.circle,
                    color: isPassenger
                        ? MiBusColors.userLocation
                        : MiBusColors.surface,
                    border: Border.all(
                      width: 3,
                      color: isPassenger
                          ? const Color(0xFFDBE7FD)
                          : MiBusColors.primary,
                    ),
                  ),
                ),
                if (!last)
                  Expanded(
                    child: Container(
                      width: 3,
                      constraints: const BoxConstraints(minHeight: 22),
                      color: const Color(0xFFBFDCD1),
                    ),
                  ),
              ],
            ),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: Wrap(
                spacing: 6,
                runSpacing: 4,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  Text(
                    label,
                    style: TextStyle(
                      fontSize: 14,
                      fontWeight: isPassenger ? FontWeight.w600 : null,
                      color: isPassenger
                          ? const Color(0xFF1D4ED8)
                          : MiBusColors.ink,
                    ),
                  ),
                  for (final view in row.buses) _BusChip(view: view),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _BusChip extends StatelessWidget {
  const _BusChip({required this.view});

  final LiveBusView view;

  @override
  Widget build(BuildContext context) {
    final number = view.bus.internalNumber;
    return DecoratedBox(
      key: ValueKey('strip-bus-${view.bus.busId}'),
      decoration: BoxDecoration(
        color: view.stale ? MiBusColors.borderInput : MiBusColors.bus,
        borderRadius: BorderRadius.circular(8),
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
        child: Text(
          number == null ? 'bus' : 'bus $number',
          style: TextStyle(
            fontSize: 12,
            fontWeight: FontWeight.w600,
            color: view.stale ? MiBusColors.label : MiBusColors.onBus,
          ),
        ),
      ),
    );
  }
}
