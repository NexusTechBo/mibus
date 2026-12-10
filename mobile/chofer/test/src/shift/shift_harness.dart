import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/app/chofer_app.dart';
import 'package:mibus_chofer/src/app/providers.dart';
import 'package:mibus_chofer/src/app/router.dart';
import 'package:mibus_chofer/src/auth/session_store.dart';
import 'package:mibus_chofer/src/device/device_checks.dart';
import 'package:mibus_chofer/src/device/device_identity.dart';
import 'package:mibus_chofer/src/permissions/permission_providers.dart';
import 'package:mibus_chofer/src/shift/assignment_provider.dart';
import 'package:mibus_chofer/src/shift/shift_repository.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';
import 'package:mibus_chofer/src/tracking/tracking_controller.dart';
import 'package:mibus_chofer/src/tracking/tracking_providers.dart';
import 'package:mibus_core/api.dart';

import '../auth/fakes.dart';
import '../permissions/fakes.dart';
import '../tracking/fakes.dart';

final DateTime shiftStartedAt = DateTime.utc(2026, 12, 4, 11, 46);

List<Map<String, Object?>> routeEndsJson() => [
  {'direction': 'Outbound', 'fromName': 'Cala Cala', 'toName': 'La Cancha'},
  {'direction': 'Inbound', 'fromName': 'La Cancha', 'toName': 'Cala Cala'},
];

Map<String, Object?> driverJson({
  String licenseExpiresOn = '2027-06-30',
  bool expiringSoon = false,
  bool expired = false,
}) => {
  'name': 'Carlos Mamani Quispe',
  'licenseExpiresOn': licenseExpiresOn,
  'licenseExpiringSoon': expiringSoon,
  'licenseExpired': expired,
};

Map<String, Object?> busJson({
  String id = 'bus-2',
  String internalNumber = '12',
  String plate = '9001XYZ',
  bool inShift = false,
  List<Map<String, Object?>>? routeEnds,
}) => {
  'id': id,
  'internalNumber': internalNumber,
  'plate': plate,
  'lineId': 'line-1',
  'lineCode': '105',
  'inShift': inShift,
  'routeEnds': routeEnds ?? routeEndsJson(),
};

Map<String, Object?> tripJson({
  String id = 'trip-3',
  int sequence = 3,
  String direction = 'Outbound',
  DateTime? startedAt,
}) => {
  'id': id,
  'sequence': sequence,
  'direction': direction,
  'routeId': 'route-$direction',
  'startedAt': (startedAt ?? shiftStartedAt).toIso8601String(),
};

Map<String, Object?> shiftJson({
  String id = 'shift-1',
  String status = 'Active',
  String busId = 'bus-1',
  String internalNumber = '27',
  DateTime? startedAt,
  Map<String, Object?>? trip,
  bool withTrip = true,
  int tripCount = 3,
  Map<String, Object?>? occupancy,
  List<Map<String, Object?>>? routeEnds,
}) => {
  'id': id,
  'status': status,
  'bus': {'id': busId, 'internalNumber': internalNumber, 'plate': '9002XYZ'},
  'line': {'id': 'line-1', 'code': '105', 'name': 'Línea 105'},
  'startedAt': (startedAt ?? shiftStartedAt).toIso8601String(),
  'endedAt': null,
  'currentTrip': withTrip ? (trip ?? tripJson()) : null,
  'tripCount': tripCount,
  'occupancy': occupancy,
  'routeEnds': routeEnds ?? routeEndsJson(),
};

Map<String, Object?> occupancyJson(String level, DateTime reportedAt) => {
  'level': level,
  'reportedAt': reportedAt.toIso8601String(),
};

Map<String, Object?> neighborJson(String internalNumber, int minutes) => {
  'busId': 'bus-$internalNumber',
  'internalNumber': internalNumber,
  'gapM': minutes * 400,
  'gapMinutes': minutes,
};

Map<String, Object?> neighborsJson({
  Map<String, Object?>? ahead,
  Map<String, Object?>? behind,
}) => {
  'ahead': ahead,
  'behind': behind,
  'computedAt': fixedNow.toIso8601String(),
};

Map<String, Object?> progressJson({
  String tripId = 'trip-3',
  int progressM = 6200,
  int routeLengthM = 10000,
}) => {
  'tripId': tripId,
  'progressM': progressM,
  'routeLengthM': routeLengthM,
  'recordedAt': fixedNow.toIso8601String(),
};

Map<String, Object?> summaryJson({
  required String id,
  String internalNumber = '27',
  required DateTime startedAt,
  DateTime? endedAt,
  int trips = 6,
  int minutes = 464,
  num? km = 92.4,
}) => {
  'id': id,
  'status': endedAt == null ? 'Active' : 'Ended',
  'bus': {'id': 'bus-1', 'internalNumber': internalNumber, 'plate': '9002XYZ'},
  'line': {'id': 'line-1', 'code': '105', 'name': 'Línea 105'},
  'startedAt': startedAt.toIso8601String(),
  'endedAt': endedAt?.toIso8601String(),
  'tripCount': trips,
  'durationMinutes': minutes,
  'distanceKm': km,
};

Map<String, Object?> historyJson({
  required String period,
  int shifts = 0,
  int trips = 0,
  int minutes = 0,
  num? km,
  List<Map<String, Object?>> items = const [],
  int? total,
  int page = 1,
  int pageSize = 20,
}) => {
  'period': period,
  'from': DateTime.utc(2026, 12, 1, 4).toIso8601String(),
  'totals': {
    'shifts': shifts,
    'trips': trips,
    'durationMinutes': minutes,
    'distanceKm': km,
  },
  'shifts': {
    'items': items,
    'total': total ?? items.length,
    'page': page,
    'pageSize': pageSize,
  },
};

final class ShiftCall {
  ShiftCall(this.method, this.path, this.query, this.body);

  final String method;

  final String path;

  final Map<String, Object?> query;

  final Map<String, Object?>? body;

  String get key => '$method $path';
}

typedef ShiftHandler = FutureOr<FakeReply> Function(ShiftCall call);

typedef HistoryHandler = Map<String, Object?> Function(
  String period,
  int page,
  int pageSize,
);

final class FakeShiftBackend implements HttpClientAdapter {
  FakeShiftBackend(this._now);

  final DateTime Function() _now;

  Map<String, Object?> driver = driverJson();
  Map<String, Object?>? activeShift;
  Map<String, Object?>? suggestedBus = busJson();
  Map<String, Object?>? neighbors;
  Map<String, Object?>? progress;
  List<Map<String, Object?>> buses = [
    busJson(),
    busJson(id: 'bus-3', internalNumber: '31', plate: '3131ABC', inShift: true),
  ];
  HistoryHandler history = (period, page, pageSize) =>
      historyJson(period: period, page: page, pageSize: pageSize);

  final Map<String, ShiftHandler> overrides = {};
  final Set<String> offline = {};
  bool allOffline = false;
  final List<ShiftCall> calls = [];

  List<ShiftCall> callsTo(String key) => [
    for (final call in calls)
      if (call.key == key) call,
  ];

  static String endPath(String id) => 'POST /driver/shifts/$id/end';

  static String switchPath(String id) =>
      'POST /driver/shifts/$id/trips/switch-direction';

  static String occupancyPath(String id) => 'PUT /driver/shifts/$id/occupancy';

  static const String assignmentPath = 'GET /driver/me/assignment';

  static const String startPath = 'POST /driver/shifts';

  static const String busesPath = 'GET /driver/buses';

  static const String historyPath = 'GET /driver/shifts';

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    final raw = options.data;
    final body = switch (raw) {
      final String text when text.isNotEmpty =>
        jsonDecode(text) as Map<String, Object?>,
      final Map<Object?, Object?> map =>
        jsonDecode(jsonEncode(map)) as Map<String, Object?>,
      _ => null,
    };
    final call = ShiftCall(options.method, options.uri.path, {
      for (final MapEntry(:key, :value) in options.uri.queryParameters.entries)
        key: value,
    }, body);
    calls.add(call);
    if (allOffline || offline.contains(call.key)) {
      throw DioException(
        requestOptions: options,
        type: DioExceptionType.connectionError,
        error: 'sin red',
      );
    }
    final override = overrides[call.key];
    final reply = override != null ? await override(call) : _default(call);
    return ResponseBody.fromString(
      reply.body == null ? '' : jsonEncode(reply.body),
      reply.status,
      headers: {
        Headers.contentTypeHeader: [
          reply.status >= 400 ? 'application/problem+json' : 'application/json',
        ],
      },
    );
  }

  FakeReply _default(ShiftCall call) {
    final active = activeShift;
    final shiftId = active?['id'];
    if (call.key == assignmentPath) {
      return FakeReply(200, {
        'driver': driver,
        'activeShift': active,
        'suggestedBus': suggestedBus,
        'neighbors': neighbors,
        'progress': progress,
      });
    }
    if (call.key == startPath) {
      final busId = call.body?['busId'] as String?;
      final bus = [
        ...buses,
        ?suggestedBus,
      ].where((bus) => bus['id'] == busId).firstOrNull;
      final started = shiftJson(
        busId: busId ?? 'bus-1',
        internalNumber: bus?['internalNumber'] as String? ?? '27',
        startedAt: _now(),
        trip: tripJson(
          id: 'trip-1',
          sequence: 1,
          direction: call.body?['direction'] as String? ?? 'Outbound',
          startedAt: _now(),
        ),
        tripCount: 1,
      );
      activeShift = started;
      return FakeReply(201, started);
    }
    if (call.key == busesPath) {
      final q = (call.query['q'] as String?)?.toLowerCase();
      final page = int.parse(call.query['page'] as String? ?? '1');
      final pageSize = int.parse(call.query['pageSize'] as String? ?? '30');
      final matching = [
        for (final bus in buses)
          if (q == null ||
              (bus['internalNumber'] as String).toLowerCase().contains(q) ||
              (bus['plate'] as String).toLowerCase().contains(q))
            bus,
      ];
      return FakeReply(200, {
        'items': matching.skip((page - 1) * pageSize).take(pageSize).toList(),
        'total': matching.length,
        'page': page,
        'pageSize': pageSize,
      });
    }
    if (call.key == historyPath) {
      return FakeReply(
        200,
        history(
          call.query['period'] as String? ?? 'Today',
          int.parse(call.query['page'] as String? ?? '1'),
          int.parse(call.query['pageSize'] as String? ?? '20'),
        ),
      );
    }
    if (active != null && shiftId is String) {
      if (call.key == 'GET /driver/shifts/$shiftId') {
        return FakeReply(200, active);
      }
      if (call.key == switchPath(shiftId)) {
        final trip = active['currentTrip'] as Map<String, Object?>?;
        final sequence = (trip?['sequence'] as int? ?? 0) + 1;
        final updated = {
          ...active,
          'currentTrip': tripJson(
            id: 'trip-$sequence',
            sequence: sequence,
            direction: call.body?['direction'] as String? ?? 'Inbound',
            startedAt: _now(),
          ),
          'tripCount': sequence,
        };
        activeShift = updated;
        return FakeReply(200, updated);
      }
      if (call.key == endPath(shiftId)) {
        activeShift = null;
        return FakeReply(200, {
          ...active,
          'status': 'Ended',
          'endedAt': _now().toIso8601String(),
        });
      }
      if (call.key == occupancyPath(shiftId)) {
        activeShift = {
          ...active,
          'occupancy': occupancyJson(call.body?['level'] as String, _now()),
        };
        return const FakeReply(204);
      }
    }
    return FakeReply.problem(404, 'not-found');
  }

  @override
  void close({bool force = false}) {}
}

final class FakeHealthProbe implements HealthProbe {
  ConnectionCheck result = const ConnectionCheck(
    reachable: true,
    clockSkew: Duration.zero,
  );
  Completer<ConnectionCheck>? gate;
  Exception? error;

  @override
  Future<ConnectionCheck> check() async {
    if (gate case final gate?) return gate.future;
    if (error case final error?) throw error;
    return result;
  }
}

final class FakeBatteryReader implements BatteryReader {
  BatteryCheck? result = const BatteryCheck(level: 80, charging: false);

  @override
  Future<BatteryCheck?> read() async => result;
}

final class ShiftHarness {
  ShiftHarness() {
    backend = FakeShiftBackend(clock.now);
    KeyValueStore(db)
        .write(OnboardingController.completedAtKey, '2026-12-01T12:00:00Z');
  }

  final LocalDb db = LocalDb.inMemory();
  final MemorySecureStore secure = MemorySecureStore();
  final FakePermissionGateway gateway = FakePermissionGateway();
  final FakeTrackingBridge bridge = FakeTrackingBridge(running: true);
  final FakeClock clock = FakeClock(fixedNow);
  final FakeHealthProbe health = FakeHealthProbe();
  final FakeBatteryReader battery = FakeBatteryReader();
  late final FakeShiftBackend backend;
  int minimizeCount = 0;

  KeyValueStore get kv => KeyValueStore(db);

  ShiftRepository get repository => ShiftRepository(
    client: DriverShiftsClient(_dio()),
    kv: KeyValueStore(db),
  );

  Dio _dio() =>
      Dio(BaseOptions(baseUrl: 'http://mibus.test'))
        ..httpClientAdapter = backend;

  List<Override> get overrides => [
    localDbProvider.overrideWithValue(db),
    deviceIdentityProvider.overrideWithValue(
      const DeviceIdentity(
        deviceId: 'device-1234567890',
        manufacturer: 'samsung',
        model: 'SM-A055M',
      ),
    ),
    secureStoreProvider.overrideWithValue(secure),
    publicDioProvider.overrideWithValue(_dio()),
    shiftRepositoryProvider.overrideWithValue(repository),
    permissionGatewayProvider.overrideWithValue(gateway),
    trackingBridgeProvider.overrideWithValue(bridge),
    healthProbeProvider.overrideWithValue(health),
    batteryReaderProvider.overrideWithValue(battery),
    clockProvider.overrideWithValue(clock.now),
    minimizeAppProvider.overrideWithValue(() => minimizeCount++),
  ];

  Future<void> signIn() => SessionStore(secure).write(sessionWith());

  void dispose() => db.close();

  Future<ProviderContainer> pumpApp(
    WidgetTester tester, {
    Size size = const Size(412, 892),
    double? textScale,
    bool settle = true,
  }) async {
    tester.view.physicalSize = size;
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    if (textScale != null) {
      tester.platformDispatcher.textScaleFactorTestValue = textScale;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    }
    await tester.pumpWidget(
      ProviderScope(overrides: overrides, child: const ChoferApp()),
    );
    if (settle) {
      await tester.pumpAndSettle();
    } else {
      for (var i = 0; i < 5; i++) {
        await tester.pump();
      }
    }
    return ProviderScope.containerOf(tester.element(find.byType(ChoferApp)));
  }

  Future<void> open(
    WidgetTester tester,
    ProviderContainer container,
    String location,
  ) async {
    unawaited(container.read(routerProvider).push<Object?>(location));
    await tester.pumpAndSettle();
  }
}

Finder byKey(String key) => find.byKey(ValueKey(key));

Finder textIn(String key, String text) =>
    find.descendant(of: byKey(key), matching: find.text(text), matchRoot: true);

Future<void> tapKey(WidgetTester tester, String key) async {
  final finder = byKey(key);
  await tester.ensureVisible(finder);
  await tester.pumpAndSettle();
  await tester.tap(finder);
  await tester.pumpAndSettle();
}

Future<void> tapAndPump(WidgetTester tester, String key) async {
  final finder = byKey(key);
  await tester.ensureVisible(finder);
  await tester.pump();
  await tester.tap(finder);
  for (var i = 0; i < 6; i++) {
    await tester.pump(const Duration(milliseconds: 100));
  }
}
