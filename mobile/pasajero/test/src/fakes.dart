import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/about/about_screen.dart';
import 'package:mibus_pasajero/src/alerts/notification_gateway.dart';
import 'package:mibus_pasajero/src/api/public_api.dart';
import 'package:mibus_pasajero/src/app/pasajero_app.dart';
import 'package:mibus_pasajero/src/location/location_gateway.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';
import 'package:mibus_pasajero/src/map/bus_map_view.dart';
import 'package:mibus_pasajero/src/map/map_config.dart';
import 'package:mibus_pasajero/src/realtime/realtime_providers.dart';
import 'package:mibus_pasajero/src/storage/local_store.dart';

const String line105 = '00000000-0000-0000-0000-000000000105';
const String routeOut = '00000000-0000-0000-0000-0000000a0105';
const String routeIn = '00000000-0000-0000-0000-0000000b0105';
const String bus27 = '00000000-0000-0000-0000-00000000b027';
const String bus08 = '00000000-0000-0000-0000-00000000b008';

const GeoPoint heroinas = (lat: -17.3920, lng: -66.1560);

final class MapBuild {
  const MapBuild({
    required this.config,
    required this.buses,
    this.userLocation,
    this.route,
    this.focus,
    this.onLongPress,
    this.onCameraIdle,
  });

  final BusMapConfig config;
  final List<MapBus> buses;
  final GeoPoint? userLocation;
  final MapRoute? route;
  final MapFocus? focus;
  final ValueChanged<GeoPoint>? onLongPress;
  final ValueChanged<GeoPoint>? onCameraIdle;
}

final class FakeBusMapView implements BusMapView {
  final List<MapBuild> builds = [];

  MapBuild get last => builds.last;

  List<MapBus> get lastBuses => last.buses;

  @override
  Widget build({
    Key? key,
    required BusMapConfig config,
    required List<MapBus> buses,
    GeoPoint? userLocation,
    MapRoute? route,
    MapFocus? focus,
    ValueChanged<GeoPoint>? onLongPress,
    ValueChanged<GeoPoint>? onCameraIdle,
  }) {
    builds.add(
      MapBuild(
        config: config,
        buses: buses,
        userLocation: userLocation,
        route: route,
        focus: focus,
        onLongPress: onLongPress,
        onCameraIdle: onCameraIdle,
      ),
    );
    return ColoredBox(
      key: key,
      color: MiBusColors.background,
      child: Center(child: Text('Mapa falso · ${buses.length} buses')),
    );
  }
}

final class FakeLiveFeed implements LiveFeed {
  final _busMoved = StreamController<BusMoved>.broadcast(sync: true);
  final _lineBusMoved = StreamController<LineBusMovedEvent>.broadcast(
    sync: true,
  );
  final _busRemoved = StreamController<BusRemoved>.broadcast(sync: true);
  final _snapshots = StreamController<LineSnapshot>.broadcast(sync: true);
  final _status = StreamController<LiveFeedStatus>.broadcast(sync: true);
  final _failures = StreamController<ConnectionFailure>.broadcast();
  final _joinFailures = StreamController<JoinFailure>.broadcast(sync: true);
  final List<(String, Direction)> joined = [];
  final List<String> calls = [];
  LiveFeedStatus _current = LiveFeedStatus.disconnected;
  bool connectOnRequest = true;
  bool disposed = false;

  void setStatus(LiveFeedStatus status) {
    _current = status;
    _status.add(status);
  }

  void snapshot(String lineId, Direction direction, List<BusMoved> buses) =>
      _snapshots.add(
        LineSnapshot(lineId: lineId, direction: direction, buses: buses),
      );

  void lineMoved(String lineId, Direction direction, LineBusMoved bus) =>
      _lineBusMoved.add(
        LineBusMovedEvent(lineId: lineId, direction: direction, bus: bus),
      );

  void removed(BusRemoved event) => _busRemoved.add(event);

  void failJoin(String lineId, Direction direction) => _joinFailures.add(
    JoinFailure(lineId: lineId, direction: direction, error: 'JoinLine falló'),
  );

  @override
  Stream<BusMoved> get busMoved => _busMoved.stream;

  @override
  Stream<LineBusMovedEvent> get lineBusMoved => _lineBusMoved.stream;

  @override
  Stream<BusRemoved> get busRemoved => _busRemoved.stream;

  @override
  Stream<LineSnapshot> get snapshots => _snapshots.stream;

  @override
  Stream<LiveFeedStatus> get statusChanges => _status.stream;

  @override
  Stream<ConnectionFailure> get connectionFailures => _failures.stream;

  @override
  Stream<JoinFailure> get joinFailures => _joinFailures.stream;

  @override
  LiveFeedStatus get status => _current;

  @override
  int get reconnectCount => 0;

  @override
  Object? get lastError => null;

  @override
  Future<void> connect() async {
    calls.add('connect');
    if (connectOnRequest) setStatus(LiveFeedStatus.connected);
  }

  @override
  Future<void> reconnectNow() async {
    calls.add('reconnectNow');
    if (connectOnRequest) setStatus(LiveFeedStatus.connected);
  }

  @override
  Future<void> disconnect() async {
    calls.add('disconnect');
    setStatus(LiveFeedStatus.disconnected);
  }

  @override
  Future<void> joinLine(String lineId, Direction direction) async {
    calls.add('join:$lineId:${direction.wireName}');
    joined.add((lineId, direction));
  }

  @override
  Future<void> leaveLine(String lineId, Direction direction) async {
    calls.add('leave:$lineId:${direction.wireName}');
    joined.remove((lineId, direction));
  }

  @override
  Future<void> dispose() async {
    disposed = true;
  }
}

final class FakePublicRepository implements PublicRepository {
  api.PublicArrivalsResponse arrivalsResponse = arrivalsFixture();
  Object? arrivalsError;
  List<api.PublicLineSummaryResponse> searchResults = const [];
  api.PublicLineDetailResponse detail = lineDetailFixture();
  Object? detailError;
  api.LineEtaResponse? eta = etaFixture();
  Object? etaError;
  List<api.PublicLiveBusResponse> buses = const [];
  Object? busesError;
  api.PublicFareQuoteResponse quote = fareQuoteFixture();
  Object? quoteError;
  final List<String> calls = [];

  @override
  Future<api.PublicArrivalsResponse> arrivals(GeoPoint origin) async {
    calls.add('arrivals:${origin.lat},${origin.lng}');
    if (arrivalsError case final error?) throw error;
    return arrivalsResponse;
  }

  @override
  Future<List<api.PublicLineSummaryResponse>> searchLines(
    String query, {
    GeoPoint? near,
  }) async {
    calls.add('search:$query');
    return searchResults;
  }

  @override
  Future<api.PublicLineDetailResponse> lineDetail(String lineId) async {
    calls.add('detail:$lineId');
    if (detailError case final error?) throw error;
    return detail;
  }

  @override
  Future<api.LineEtaResponse> lineEta(
    String lineId,
    Direction direction,
    GeoPoint origin,
  ) async {
    calls.add('eta:$lineId:${direction.wireName}');
    if (etaError case final error?) throw error;
    return eta!;
  }

  @override
  Future<List<api.PublicLiveBusResponse>> lineBuses(String lineId) async {
    calls.add('buses:$lineId');
    if (busesError case final error?) throw error;
    return buses;
  }

  @override
  Future<api.PublicFareQuoteResponse> fareQuote(
    String lineId,
    GeoPoint from,
  ) async {
    calls.add('quote:$lineId:${from.lat},${from.lng}');
    if (quoteError case final error?) throw error;
    return quote;
  }

  int count(String prefix) => calls.where((c) => c.startsWith(prefix)).length;
}

final class FakeNotificationGateway implements NotificationGateway {
  NotificationAccess access = NotificationAccess.granted;
  int permissionRequests = 0;
  int settingsOpened = 0;
  bool failSchedule = false;
  final List<({int id, String title, String body})> shown = [];
  final Map<int, ({DateTime at, String title, String body})> scheduled = {};
  final List<int> cancelled = [];

  set grant(bool value) =>
      access = value ? NotificationAccess.granted : NotificationAccess.denied;

  @override
  Future<NotificationAccess> requestPermission() async {
    permissionRequests++;
    return access;
  }

  @override
  Future<bool> openSettings() async {
    settingsOpened++;
    return true;
  }

  @override
  Future<bool> isPending(int id) async => scheduled.containsKey(id);

  void deliver(int id) {
    final entry = scheduled.remove(id);
    if (entry != null) {
      shown.add((id: id, title: entry.title, body: entry.body));
    }
  }

  @override
  Future<void> show({
    required int id,
    required String title,
    required String body,
  }) async {
    shown.add((id: id, title: title, body: body));
  }

  @override
  Future<void> schedule({
    required int id,
    required DateTime at,
    required String title,
    required String body,
  }) async {
    if (failSchedule) throw const NotificationFailure();
    scheduled[id] = (at: at, title: title, body: body);
  }

  @override
  Future<void> cancel(int id) async {
    cancelled.add(id);
    scheduled.remove(id);
  }
}

final class NotificationFailure implements Exception {
  const NotificationFailure();
}

final class FakeUrlOpener {
  final List<Uri> opened = [];
  bool result = true;

  Future<bool> call(Uri uri) async {
    opened.add(uri);
    return result;
  }
}

final class FakeLocationGateway implements LocationGateway {
  FakeLocationGateway({
    this.access = const LocationAccess(
      permission: LocationPermissionState.granted,
    ),
  });

  LocationAccess access;
  LocationAccess? afterRequest;
  int requests = 0;
  final StreamController<GeoFix> fixes = StreamController.broadcast(sync: true);

  @override
  Future<LocationAccess> check() async => access;

  @override
  Future<LocationAccess> request() async {
    requests++;
    access = afterRequest ?? access;
    return access;
  }

  @override
  Stream<GeoFix> positions() => fixes.stream;

  @override
  Future<bool> openSettings() async => true;

  void emit(GeoPoint point, {double accuracyM = 8}) =>
      fixes.add(GeoFix(point: point, accuracyM: accuracyM));
}

final class MemoryLocalStore implements LocalStore {
  final Map<String, Object?> values = {};

  @override
  Future<Object?> read(String key) async => values[key];

  @override
  Future<void> write(String key, Object? value) async => values[key] = value;

  @override
  Future<void> delete(String key) async => values.remove(key);
}

final class TestClock {
  Duration elapsed = Duration.zero;
  DateTime wall = DateTime.utc(2026, 12, 10, 14);

  void advance(Duration duration) {
    elapsed += duration;
    wall = wall.add(duration);
  }
}

api.PublicArrivalsResponse arrivalsFixture({
  bool liveAvailable = true,
  int etaSeconds = 180,
}) => api.PublicArrivalsResponse.fromJson({
  'computedAt': '2026-12-10T14:00:00Z',
  'liveAvailable': liveAvailable,
  'lines': [
    {
      'lineId': line105,
      'code': '105',
      'name': 'Cala Cala – La Cancha',
      'color': '#0E6B55',
      'centralName': 'Central Cochabamba',
      'directions': [
        {
          'direction': 'Outbound',
          'toName': 'La Cancha',
          'distanceToRouteM': 120,
          'busesInService': liveAvailable ? 3 : null,
          'nextBus': liveAvailable
              ? {
                  'busId': bus27,
                  'internalNumber': '27',
                  'etaSeconds': etaSeconds,
                  'distanceM': 350,
                  'occupancy': 'Empty',
                  'lat': -17.39,
                  'lng': -66.15,
                  'recordedAt': '2026-12-10T14:00:00Z',
                }
              : null,
        },
        {
          'direction': 'Inbound',
          'toName': 'Cala Cala',
          'distanceToRouteM': 300,
          'busesInService': liveAvailable ? 2 : null,
          'nextBus': null,
        },
      ],
    },
  ],
});

api.PublicLineDetailResponse lineDetailFixture({
  String outboundRouteId = routeOut,
  Map<String, Object?>? fares,
  Map<String, Object?>? scheduledFares,
  bool inboundFirst = false,
}) => api.PublicLineDetailResponse.fromJson({
  'id': line105,
  'code': '105',
  'name': 'Cala Cala – La Cancha',
  'color': '#0E6B55',
  'centralName': 'Central Cochabamba',
  'routes': [
    if (!inboundFirst)
      _route(outboundRouteId, 'Outbound', 'Cala Cala', 'La Cancha'),
    _route(routeIn, 'Inbound', 'La Cancha', 'Cala Cala'),
    if (inboundFirst)
      _route(outboundRouteId, 'Outbound', 'Cala Cala', 'La Cancha'),
  ],
  'fares': {'current': fares, 'scheduled': scheduledFares},
});

const String zoneCbba = '00000000-0000-0000-0000-00000000c0b1';
const String zoneQuilla = '00000000-0000-0000-0000-00000000c0b2';

Map<String, Object?> _zone(String id, String name) => {'id': id, 'name': name};

Map<String, Object?> _segment(
  String from,
  String to,
  int general, {
  int? student,
  int? senior,
}) => {
  'originZone': from == zoneCbba
      ? _zone(zoneCbba, 'Cochabamba')
      : _zone(zoneQuilla, 'Quillacollo'),
  'destinationZone': to == zoneCbba
      ? _zone(zoneCbba, 'Cochabamba')
      : _zone(zoneQuilla, 'Quillacollo'),
  'amounts': {'general': general, 'student': student, 'senior': senior},
};

Map<String, Object?> fareTableJson({
  int version = 3,
  String effectiveFrom = '2026-12-01T04:00:00Z',
  int general = 300,
}) => {
  'version': version,
  'effectiveFrom': effectiveFrom,
  'categories': [
    {
      'category': 'General',
      'calculation': 'FixedAmount',
      'discountPercent': null,
    },
    {
      'category': 'Student',
      'calculation': 'DiscountPercent',
      'discountPercent': 50,
    },
  ],
  'segments': [
    _segment(zoneCbba, zoneCbba, general, student: general ~/ 2),
    _segment(zoneCbba, zoneQuilla, 400, student: 200),
    _segment(zoneQuilla, zoneCbba, 400, student: 200),
    _segment(zoneQuilla, zoneQuilla, 200, student: 100),
  ],
};

api.PublicFareQuoteResponse fareQuoteFixture({bool inZone = true}) =>
    api.PublicFareQuoteResponse.fromJson({
      'fareVersion': 3,
      'originZone': inZone ? _zone(zoneCbba, 'Cochabamba') : null,
      'destinationZone': null,
      'segment': null,
      'segments': <Object?>[],
    });

api.PublicLiveBusResponse liveBusFixture({
  required String busId,
  required int progressM,
  String direction = 'Outbound',
  String routeId = routeOut,
  double avgSpeedKmh = 18,
}) => api.PublicLiveBusResponse.fromJson({
  'busId': busId,
  'lineId': line105,
  'direction': direction,
  'lat': -17.39,
  'lng': -66.15,
  'speedKmh': avgSpeedKmh,
  'heading': 90,
  'recordedAt': '2026-12-10T14:00:00Z',
  'internalNumber': busId.substring(busId.length - 2),
  'plate': null,
  'progressM': progressM,
  'routeLengthM': 6000,
  'avgSpeedKmh': avgSpeedKmh,
  'occupancy': null,
  'routeId': routeId,
});

Map<String, Object?> _route(
  String id,
  String direction,
  String from,
  String to,
) => {
  'id': id,
  'direction': direction,
  'version': 1,
  'lengthM': 6000,
  'geometry': {
    'type': 'LineString',
    'coordinates': [
      [-66.16, -17.38],
      [-66.155, -17.39],
      [-66.15, -17.40],
    ],
  },
  'landmarks': [
    _landmark(from, 0),
    _landmark('Av. América', 1500),
    _landmark('Plaza 14 de Septiembre', 4000),
    _landmark(to, 6000),
  ],
  'fromName': from,
  'toName': to,
};

Map<String, Object?> _landmark(String name, int progressM) => {
  'name': name,
  'point': {
    'type': 'Point',
    'coordinates': [-66.155, -17.39],
  },
  'progressM': progressM,
};

api.LineEtaResponse etaFixture({
  String routeId = routeOut,
  int passengerProgressM = 3000,
  bool farFromRoute = false,
  List<Map<String, Object?>>? buses,
}) => api.LineEtaResponse.fromJson({
  'lineId': line105,
  'direction': 'Outbound',
  'routeId': routeId,
  'routeLengthM': 6000,
  'passengerProgressM': passengerProgressM,
  'distanceToRouteM': farFromRoute ? 800 : 40,
  'farFromRoute': farFromRoute,
  'computedAt': '2026-12-10T14:00:00Z',
  'buses':
      buses ??
      [
        {
          'busId': bus27,
          'internalNumber': '27',
          'plate': '2145-KRT',
          'routeId': routeOut,
          'progressM': 2650,
          'distanceM': 350,
          'etaSeconds': 180,
          'speedKmhUsed': 18.0,
          'occupancy': 'Empty',
          'recordedAt': '2026-12-10T14:00:00Z',
        },
      ],
});

BusMoved busMovedFixture({
  String busId = bus27,
  String internalNumber = '27',
  String plate = '2145-KRT',
  int? progressM = 2650,
  double? speedKmh = 20,
  double? avgSpeedKmh = 18,
  DateTime? recordedAt,
  Occupancy? occupancy = Occupancy.empty,
  String? routeId = routeOut,
}) => BusMoved(
  busId: busId,
  lineId: line105,
  direction: Direction.outbound,
  lat: -17.39,
  lng: -66.15,
  recordedAt: recordedAt ?? DateTime.utc(2026, 12, 10, 14),
  speedKmh: speedKmh,
  internalNumber: internalNumber,
  plate: plate,
  progressM: progressM,
  avgSpeedKmh: avgSpeedKmh,
  occupancy: occupancy,
  routeId: routeId,
);

final class AppHarness {
  AppHarness({FakeLocationGateway? location})
    : location = location ?? FakeLocationGateway();

  final FakeBusMapView mapView = FakeBusMapView();
  final FakeLiveFeed feed = FakeLiveFeed();
  final FakePublicRepository repository = FakePublicRepository();
  final FakeLocationGateway location;
  final MemoryLocalStore store = MemoryLocalStore()
    ..values[locationAskedKey] = true;
  final TestClock clock = TestClock();
  final FakeNotificationGateway notifications = FakeNotificationGateway();
  final FakeUrlOpener urls = FakeUrlOpener();
  late ProviderContainer container;

  List<Override> get overrides => [
    busMapViewProvider.overrideWithValue(mapView),
    liveFeedFactoryProvider.overrideWithValue(() => feed),
    publicRepositoryProvider.overrideWithValue(repository),
    locationGatewayProvider.overrideWithValue(location),
    localStoreProvider.overrideWithValue(store),
    settingsStoreProvider.overrideWithValue(store),
    monotonicClockProvider.overrideWithValue(() => clock.elapsed),
    wallClockProvider.overrideWithValue(() => clock.wall),
    notificationGatewayProvider.overrideWithValue(notifications),
    urlOpenerProvider.overrideWithValue(urls.call),
    appVersionProvider.overrideWith((ref) async => '0.1.0 (1)'),
  ];

  Future<void> pumpApp(WidgetTester tester, {double textScale = 1}) async {
    if (textScale != 1) {
      tester.platformDispatcher.textScaleFactorTestValue = textScale;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    }
    await tester.pumpWidget(
      ProviderScope(overrides: overrides, child: const PasajeroApp()),
    );
    container = ProviderScope.containerOf(
      tester.element(find.byType(PasajeroApp)),
    );
    await tester.pumpAndSettle();
  }

  Future<void> unmount(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox.shrink());
  }
}
