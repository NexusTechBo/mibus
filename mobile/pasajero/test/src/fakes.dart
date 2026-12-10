import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/pasajero_app.dart';
import 'package:mibus_pasajero/src/map/bus_map_view.dart';
import 'package:mibus_pasajero/src/map/map_config.dart';
import 'package:mibus_pasajero/src/map/simulated_fleet.dart';
import 'package:mibus_pasajero/src/realtime/realtime_providers.dart';

final class FakeBusMapView implements BusMapView {
  final List<List<MapBus>> builds = [];
  BusMapConfig? lastConfig;

  List<MapBus> get lastBuses => builds.last;

  @override
  Widget build({
    Key? key,
    required BusMapConfig config,
    required List<MapBus> buses,
  }) {
    lastConfig = config;
    builds.add(buses);
    return ColoredBox(
      key: key,
      color: MiBusColors.background,
      child: Center(child: Text('Mapa falso · ${buses.length} buses')),
    );
  }
}

const List<MapBus> fixedBuses = [
  MapBus(id: 'a', position: (lat: -17.39, lng: -66.15), label: '1'),
  MapBus(id: 'b', position: (lat: -17.40, lng: -66.16), label: '2'),
];

final class OfflineFeed implements LiveFeed {
  final _busMoved = StreamController<BusMoved>.broadcast();
  final _busRemoved = StreamController<BusRemoved>.broadcast();
  final _snapshots = StreamController<LineSnapshot>.broadcast();
  final _status = StreamController<LiveFeedStatus>.broadcast();
  final _failures = StreamController<ConnectionFailure>.broadcast();
  bool disposed = false;

  @override
  Stream<BusMoved> get busMoved => _busMoved.stream;

  @override
  Stream<BusRemoved> get busRemoved => _busRemoved.stream;

  @override
  Stream<LineSnapshot> get snapshots => _snapshots.stream;

  @override
  Stream<LiveFeedStatus> get statusChanges => _status.stream;

  @override
  Stream<ConnectionFailure> get connectionFailures => _failures.stream;

  @override
  LiveFeedStatus get status => LiveFeedStatus.disconnected;

  @override
  int get reconnectCount => 0;

  @override
  Object? get lastError => null;

  @override
  Future<void> connect() async {}

  @override
  Future<void> reconnectNow() async {}

  @override
  Future<void> disconnect() async {}

  @override
  Future<void> joinLine(String lineId, Direction direction) async {}

  @override
  Future<void> leaveLine(String lineId, Direction direction) async {}

  @override
  Future<void> dispose() async {
    disposed = true;
    await Future.wait([
      _busMoved.close(),
      _busRemoved.close(),
      _snapshots.close(),
      _status.close(),
      _failures.close(),
    ]);
  }
}

final class _FixedBuses extends SimulatedBusesController {
  @override
  List<MapBus> build() => fixedBuses;
}

final class AppHarness {
  final FakeBusMapView mapView = FakeBusMapView();
  final List<OfflineFeed> feeds = [];

  Future<void> pumpApp(WidgetTester tester, {bool simulate = false}) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          busMapViewProvider.overrideWithValue(mapView),
          liveFeedFactoryProvider.overrideWithValue(() {
            final feed = OfflineFeed();
            feeds.add(feed);
            return feed;
          }),
          if (!simulate) simulatedBusesProvider.overrideWith(_FixedBuses.new),
        ],
        child: const PasajeroApp(),
      ),
    );
    await tester.pumpAndSettle();
  }

  Future<void> pumpScreen(WidgetTester tester, Widget screen) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          busMapViewProvider.overrideWithValue(mapView),
          simulatedBusesProvider.overrideWith(_FixedBuses.new),
        ],
        child: MaterialApp(
          theme: buildMiBusTheme(MiBusThemeMetrics.passenger),
          home: screen,
        ),
      ),
    );
  }

  Future<void> unmount(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox.shrink());
  }
}
