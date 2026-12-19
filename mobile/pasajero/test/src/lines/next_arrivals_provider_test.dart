import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/alerts/arrival_alert_monitor.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/lines/eta_estimator.dart';
import 'package:mibus_pasajero/src/lines/line_eta_provider.dart';
import 'package:mibus_pasajero/src/lines/live_line_provider.dart';
import 'package:mibus_pasajero/src/lines/live_line_state.dart';
import 'package:mibus_pasajero/src/lines/next_arrivals_provider.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';

import '../fakes.dart';
import '../provider_harness.dart';

const LineKey outbound = (lineId: line105, direction: Direction.outbound);

const String otherRoute = '00000000-0000-0000-0000-0000000b0105';

const String bus11 = '00000000-0000-0000-0000-00000000b011';

const Duration receivedAt = Duration(seconds: 100);

Map<String, Object?> serverBus(
  String busId, {
  String internalNumber = '27',
  String routeId = routeOut,
  int progressM = 2650,
  int distanceM = 350,
  int etaSeconds = 180,
}) => {
  'busId': busId,
  'internalNumber': internalNumber,
  'plate': '2145-KRT',
  'routeId': routeId,
  'progressM': progressM,
  'distanceM': distanceM,
  'etaSeconds': etaSeconds,
  'speedKmhUsed': 18.0,
  'occupancy': 'Seats',
  'recordedAt': '2026-12-10T14:00:00Z',
};

EtaReady ready(List<Map<String, Object?>> buses) => EtaReady(
  response: etaFixture(buses: buses),
  receivedAt: receivedAt,
  origin: heroinas,
);

LiveBusView liveBus(
  String busId, {
  required int progressM,
  String? routeId = routeOut,
  Duration updatedAt = receivedAt,
  double avgSpeedKmh = 18,
  bool stale = false,
  Duration sinceUpdate = Duration.zero,
}) => LiveBusView(
  bus: LiveBus(
    busId: busId,
    lat: -17.39,
    lng: -66.15,
    recordedAt: DateTime.utc(2026, 12, 10, 14),
    updatedAt: updatedAt,
    speedKmh: avgSpeedKmh,
    avgSpeedKmh: avgSpeedKmh,
    progressM: progressM,
    routeId: routeId,
    internalNumber: busId.substring(busId.length - 2),
    occupancy: Occupancy.full,
  ),
  sinceUpdate: sinceUpdate,
  stale: stale,
);

LiveLineView liveLine(
  List<LiveBusView> buses, {
  bool hasSnapshot = true,
  LiveFeedStatus status = LiveFeedStatus.connected,
}) => LiveLineView(
  buses: buses,
  status: status,
  hasSnapshot: hasSnapshot,
  connectionEpoch: 1,
);

NextArrivals combine(
  EtaReady eta,
  LiveLineView live, {
  Duration now = receivedAt,
}) => combineArrivals(eta, live, estimator: const EtaEstimator(), now: now);

List<String> ids(NextArrivals arrivals) => [
  for (final item in arrivals.items) item.busId,
];

void main() {
  group('combineArrivals', () {
    test(
      'counts the server ETA down between events while there is no snapshot',
      () {
        final eta = ready([serverBus(bus27, etaSeconds: 180)]);

        final atStart = combine(eta, LiveLineView.initial);
        final later = combine(
          eta,
          LiveLineView.initial,
          now: receivedAt + const Duration(seconds: 50),
        );
        final past = combine(
          eta,
          LiveLineView.initial,
          now: receivedAt + const Duration(seconds: 400),
        );

        expect(atStart.status, ArrivalsStatus.ready);
        expect(atStart.items.single.etaSeconds, 180);
        expect(atStart.items.single.stale, isTrue);
        expect(atStart.items.single.occupancy, Occupancy.seats);
        expect(later.items.single.etaSeconds, 130);
        expect(past.items.single.etaSeconds, 0);
        expect(atStart.passengerProgressM, 3000);
      },
    );

    test(
      'a server bus is not stale while connected and waiting for the snapshot',
      () {
        final arrivals = combine(
          ready([serverBus(bus27)]),
          liveLine(const [], hasSnapshot: false),
        );

        expect(arrivals.items.single.stale, isFalse);
      },
    );

    test('the live position replaces the server ETA', () {
      final arrivals = combine(
        ready([serverBus(bus27, etaSeconds: 180)]),
        liveLine([liveBus(bus27, progressM: 2900)]),
      );

      final item = arrivals.items.single;
      expect(item.etaSeconds, 20);
      expect(item.distanceM, 100);
      expect(item.progressM, 2900);
      expect(item.occupancy, Occupancy.full);
    });

    test('the live ETA counts down with the time since the last position', () {
      final live = liveLine([liveBus(bus27, progressM: 2650)]);
      final eta = ready([serverBus(bus27)]);

      expect(combine(eta, live).items.single.etaSeconds, 70);
      expect(
        combine(
          eta,
          live,
          now: receivedAt + const Duration(seconds: 25),
        ).items.single.etaSeconds,
        45,
      );
    });

    test('excludes buses that moved to another route', () {
      final arrivals = combine(
        ready([
          serverBus(bus27),
          serverBus(bus08, internalNumber: '08', progressM: 1000),
        ]),
        liveLine([
          liveBus(bus27, progressM: 2650),
          liveBus(bus08, progressM: 1000, routeId: otherRoute),
          liveBus(bus11, progressM: 500, routeId: otherRoute),
        ]),
      );

      expect(ids(arrivals), [bus27]);
    });

    test('excludes buses that passed the passenger by more than 100 m', () {
      final arrivals = combine(
        ready([
          serverBus(bus27, progressM: 2650),
          serverBus(bus08, internalNumber: '08', progressM: 2000),
        ]),
        liveLine([
          liveBus(bus27, progressM: 3101),
          liveBus(bus08, progressM: 3400),
          liveBus(bus11, progressM: 2400),
        ]),
      );

      expect(ids(arrivals), [bus11]);
    });

    test('keeps a passing bus on top for up to 100 m', () {
      final arrivals = combine(
        ready([serverBus(bus27, progressM: 2650)]),
        liveLine([
          liveBus(bus27, progressM: 3060),
          liveBus(bus08, progressM: 3010),
          liveBus(bus11, progressM: 2990),
        ]),
      );

      expect(ids(arrivals), [bus27, bus08, bus11]);
      expect(arrivals.items[0].passed, isTrue);
      expect(arrivals.items[0].distanceM, 60);
      expect(arrivals.items[0].isHere, isFalse);
      expect(arrivals.items[0].etaSeconds, 0);
      expect(arrivals.items[1].passed, isTrue);
      expect(arrivals.items[1].isHere, isTrue);
      expect(arrivals.items[2].passed, isFalse);
      expect(arrivals.items[2].isHere, isTrue);
    });

    test('after a snapshot drops server buses that are no longer live', () {
      final eta = ready([
        serverBus(bus27),
        serverBus(
          bus08,
          internalNumber: '08',
          progressM: 1000,
          etaSeconds: 400,
        ),
      ]);

      expect(ids(combine(eta, liveLine(const [], hasSnapshot: false))), [
        bus27,
        bus08,
      ]);
      expect(ids(combine(eta, liveLine([liveBus(bus27, progressM: 2650)]))), [
        bus27,
      ]);
    });

    test('drops a live bus whose last position is older than 2 min', () {
      final arrivals = combine(
        ready([serverBus(bus27)]),
        liveLine([liveBus(bus27, progressM: 2650, updatedAt: Duration.zero)]),
        now: const Duration(minutes: 3),
      );

      expect(arrivals.items, isEmpty);
    });

    test('keeps the staleness and age of the live bus', () {
      final arrivals = combine(
        ready(const []),
        liveLine([
          liveBus(
            bus27,
            progressM: 2650,
            stale: true,
            sinceUpdate: const Duration(seconds: 40),
          ),
        ]),
      );

      expect(arrivals.items.single.stale, isTrue);
      expect(arrivals.items.single.approximate, isTrue);
      expect(arrivals.items.single.sinceUpdate, const Duration(seconds: 40));
    });

    test('sorts by ETA, then distance, then id, and keeps at most 5', () {
      final arrivals = combine(
        ready([
          for (var i = 0; i < 7; i++)
            serverBus(
              '00000000-0000-0000-0000-00000000c00$i',
              etaSeconds: 100 + (6 - i) * 10,
            ),
          serverBus(
            '00000000-0000-0000-0000-00000000d000',
            etaSeconds: 100,
            distanceM: 200,
          ),
        ]),
        LiveLineView.initial,
      );

      expect(arrivals.items, hasLength(maxArrivals));
      expect(ids(arrivals), [
        '00000000-0000-0000-0000-00000000d000',
        '00000000-0000-0000-0000-00000000c006',
        '00000000-0000-0000-0000-00000000c005',
        '00000000-0000-0000-0000-00000000c004',
        '00000000-0000-0000-0000-00000000c003',
      ]);
    });

    test('the arrival alert ignores passing buses', () {
      final arrivals = combine(
        ready(const []),
        liveLine([
          liveBus(bus27, progressM: 3010),
          liveBus(bus11, progressM: 2400),
        ]),
      );

      expect(ids(arrivals), [bus27, bus11]);
      expect(arrivalCandidates(arrivals).map((c) => c.busId), [bus11]);
    });

    test('passes along when the passenger is far from the route', () {
      final eta = EtaReady(
        response: etaFixture(farFromRoute: true),
        receivedAt: receivedAt,
        origin: heroinas,
      );

      final arrivals = combine(eta, LiveLineView.initial);
      expect(arrivals.farFromRoute, isTrue);
      expect(arrivals.distanceToRouteM, 800);
    });
  });

  group('nextArrivalsProvider', () {
    late AppHarness harness;
    late ProviderContainer container;

    setUp(() => harness = AppHarness());

    Future<void> settle(WidgetTester tester) async {
      for (var i = 0; i < 5; i++) {
        await tester.pump();
      }
    }

    Future<void> enterLine(
      WidgetTester tester, {
      bool withOrigin = true,
    }) async {
      container = await harness.mountContainer(
        tester,
        path: AppRoutes.lineDetailPath(line105),
      );
      if (withOrigin) {
        container.read(pickedOriginProvider.notifier).pick(heroinas);
      }
      container.listen(nextArrivalsProvider(outbound), (_, _) {});
      await settle(tester);
    }

    NextArrivals read() => container.read(nextArrivalsProvider(outbound));

    Future<void> wait(WidgetTester tester, Duration duration) async {
      harness.clock.advance(duration);
      await tester.pump(duration);
      await settle(tester);
    }

    testWidgets('without an origin reports noOrigin', (tester) async {
      await enterLine(tester, withOrigin: false);

      expect(read().status, ArrivalsStatus.noOrigin);
      await harness.unmountContainer(tester);
    });

    testWidgets('a 503 leaves the buses without an ETA', (tester) async {
      harness.repository.etaError = const ApiProblem(status: 503);
      await enterLine(tester);
      harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
      await settle(tester);

      expect(read().status, ArrivalsStatus.unavailable);
      expect(read().items, isEmpty);
      await harness.unmountContainer(tester);
    });

    testWidgets('another error reports error', (tester) async {
      harness.repository.etaError = const ApiProblem(status: 500);
      await enterLine(tester);

      expect(read().status, ArrivalsStatus.error);
      await harness.unmountContainer(tester);
    });

    testWidgets('counts the server ETA down while waiting for the snapshot', (
      tester,
    ) async {
      await enterLine(tester);
      expect(read().items.single.etaSeconds, 180);

      await wait(tester, const Duration(seconds: 30));

      expect(read().items.single.etaSeconds, 150);
      await harness.unmountContainer(tester);
    });

    testWidgets('counts the live ETA down between positions', (tester) async {
      await enterLine(tester);
      harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
      await settle(tester);
      expect(read().items.single.etaSeconds, 70);

      await wait(tester, const Duration(seconds: 20));
      expect(read().items.single.etaSeconds, 50);

      harness.feed.lineMoved(
        line105,
        Direction.outbound,
        LineBusMoved(
          busId: bus27,
          lat: -17.391,
          lng: -66.151,
          recordedAt: DateTime.utc(2026, 12, 10, 14, 0, 20),
          speedKmh: 18,
          progressM: 2900,
          routeId: routeOut,
        ),
      );
      await settle(tester);
      expect(read().items.single.etaSeconds, 20);
      await harness.unmountContainer(tester);
    });

    testWidgets('drops a bus that passed the passenger by more than 100 m', (
      tester,
    ) async {
      await enterLine(tester);
      harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
      await settle(tester);

      harness.feed.lineMoved(
        line105,
        Direction.outbound,
        LineBusMoved(
          busId: bus27,
          lat: -17.40,
          lng: -66.15,
          recordedAt: DateTime.utc(2026, 12, 10, 14, 1),
          speedKmh: 18,
          progressM: 3150,
          routeId: routeOut,
        ),
      );
      await settle(tester);

      expect(read().status, ArrivalsStatus.ready);
      expect(read().items, isEmpty);
      await harness.unmountContainer(tester);
    });

    testWidgets(
      'a bus on an unknown route is excluded and asks for a new ETA',
      (tester) async {
        await enterLine(tester);
        harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
        await settle(tester);
        final calls = harness.repository.count('eta:');

        harness.feed.snapshot(line105, Direction.outbound, [
          busMovedFixture(),
          busMovedFixture(
            busId: bus08,
            internalNumber: '08',
            progressM: 1000,
            routeId: otherRoute,
          ),
        ]);
        await settle(tester);

        expect(harness.repository.count('eta:'), calls + 1);
        expect(ids(read()), [bus27]);
        await harness.unmountContainer(tester);
      },
    );
  });
}
