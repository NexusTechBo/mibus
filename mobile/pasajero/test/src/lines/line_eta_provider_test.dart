import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/lines/line_eta_provider.dart';
import 'package:mibus_pasajero/src/lines/live_line_provider.dart';
import 'package:mibus_pasajero/src/location/geo.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';

import '../fakes.dart';
import '../provider_harness.dart';

const LineKey outbound = (lineId: line105, direction: Direction.outbound);

const String otherRoute = '00000000-0000-0000-0000-0000000b0105';

GeoPoint north(GeoPoint from, double meters) =>
    (lat: from.lat + meters / 111195, lng: from.lng);

void main() {
  late AppHarness harness;
  late ProviderContainer container;

  setUp(() => harness = AppHarness());

  Future<void> settle(WidgetTester tester) async {
    for (var i = 0; i < 5; i++) {
      await tester.pump();
    }
  }

  Future<void> enterLine(WidgetTester tester, {GeoPoint? origin}) async {
    container = await harness.mountContainer(
      tester,
      path: AppRoutes.lineDetailPath(line105),
    );
    if (origin != null) {
      container.read(pickedOriginProvider.notifier).pick(origin);
    }
    container.listen(lineEtaProvider(outbound), (_, _) {});
    await settle(tester);
  }

  Future<void> leave(WidgetTester tester) => harness.unmountContainer(tester);

  int etaCalls() => harness.repository.count('eta:');

  testWidgets('without an origin it waits and fetches once one is chosen', (
    tester,
  ) async {
    await enterLine(tester);

    expect(
      container.read(lineEtaProvider(outbound)).value,
      isA<EtaWithoutOrigin>(),
    );
    expect(etaCalls(), 0);

    container.read(pickedOriginProvider.notifier).pick(heroinas);
    await settle(tester);

    final eta = container.read(lineEtaProvider(outbound)).value;
    expect(eta, isA<EtaReady>());
    expect((eta! as EtaReady).origin, heroinas);
    expect(etaCalls(), 1);
    await leave(tester);
  });

  testWidgets('fetches once on entry even though the feed connects', (
    tester,
  ) async {
    await enterLine(tester, origin: heroinas);

    expect(harness.feed.status, LiveFeedStatus.connected);
    expect(container.read(lineEtaProvider(outbound)).value, isA<EtaReady>());
    expect(etaCalls(), 1);
    await leave(tester);
  });

  testWidgets('fetches again every 60 s while the line is on screen', (
    tester,
  ) async {
    await enterLine(tester, origin: heroinas);
    final initial = etaCalls();

    await tester.pump(const Duration(seconds: 59));
    expect(etaCalls(), initial);

    await tester.pump(const Duration(seconds: 1));
    await settle(tester);
    expect(etaCalls(), initial + 1);

    await tester.pump(const Duration(seconds: 60));
    await settle(tester);
    expect(etaCalls(), initial + 2);
    await leave(tester);
  });

  testWidgets('stops the 60 s refresh off screen or in the background', (
    tester,
  ) async {
    await enterLine(tester, origin: heroinas);
    final initial = etaCalls();

    harness.go(AppRoutes.map);
    await tester.pump(const Duration(seconds: 130));
    expect(etaCalls(), initial);

    harness.go(AppRoutes.lineDetailPath(line105));
    await settle(tester);
    final back = etaCalls();
    sendToBackground(tester);
    await tester.pump(const Duration(seconds: 130));
    expect(etaCalls(), back);

    bringToForeground(tester);
    await tester.pump(const Duration(seconds: 2));
    await settle(tester);
    expect(harness.feed.calls.last, 'reconnectNow');
    expect(etaCalls(), back + 1);

    await tester.pump(const Duration(seconds: 60));
    await settle(tester);
    expect(etaCalls(), back + 2);
    await leave(tester);
  });

  testWidgets('fetches again only after moving more than 100 m', (
    tester,
  ) async {
    await enterLine(tester, origin: heroinas);
    final initial = etaCalls();

    container.read(pickedOriginProvider.notifier).pick(north(heroinas, 90));
    await settle(tester);
    expect(etaCalls(), initial);

    container.read(pickedOriginProvider.notifier).pick(north(heroinas, 130));
    await settle(tester);
    expect(etaCalls(), initial + 1);
    final eta = container.read(lineEtaProvider(outbound)).value! as EtaReady;
    expect(eta.origin, north(heroinas, 130));
    await leave(tester);
  });

  testWidgets('fetches again when the live feed reconnects', (tester) async {
    await enterLine(tester, origin: heroinas);
    final initial = etaCalls();

    harness.feed.setStatus(LiveFeedStatus.reconnecting);
    await settle(tester);
    expect(etaCalls(), initial);

    harness.feed.setStatus(LiveFeedStatus.connected);
    await settle(tester);
    expect(etaCalls(), initial + 1);
    await leave(tester);
  });

  testWidgets('fetches again when a bus shows up on an unknown route', (
    tester,
  ) async {
    await enterLine(tester, origin: heroinas);
    final initial = etaCalls();

    harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
    await settle(tester);
    expect(etaCalls(), initial);

    harness.feed.snapshot(line105, Direction.outbound, [
      busMovedFixture(),
      busMovedFixture(busId: bus08, internalNumber: '08', routeId: otherRoute),
    ]);
    await settle(tester);
    expect(etaCalls(), initial + 1);

    harness.feed.lineMoved(
      line105,
      Direction.outbound,
      LineBusMoved(
        busId: bus08,
        lat: -17.39,
        lng: -66.15,
        recordedAt: DateTime.utc(2026, 12, 10, 14, 0, 10),
        progressM: 1000,
        routeId: otherRoute,
      ),
    );
    await settle(tester);
    expect(etaCalls(), initial + 1);
    await leave(tester);
  });

  testWidgets('a 503 means no ETA and is not retried on its own', (
    tester,
  ) async {
    harness.repository.etaError = const ApiProblem(status: 503);
    await enterLine(tester, origin: heroinas);

    expect(
      container.read(lineEtaProvider(outbound)).value,
      isA<EtaUnavailable>(),
    );
    final calls = etaCalls();
    await tester.pump(const Duration(seconds: 30));
    expect(etaCalls(), calls);
    await leave(tester);
  });

  testWidgets('keeps the previous ETA when a refresh fails', (tester) async {
    await enterLine(tester, origin: heroinas);
    final first = container.read(lineEtaProvider(outbound)).value;

    harness.repository.etaError = const ApiProblem();
    container.read(lineEtaProvider(outbound).notifier).refresh();
    await settle(tester);

    final state = container.read(lineEtaProvider(outbound));
    expect(state.hasError, isFalse);
    expect(state.value, same(first));
    await leave(tester);
  });

  testWidgets('fails when the first request fails without a 503', (
    tester,
  ) async {
    harness.repository.etaError = const ApiProblem(status: 500);
    await enterLine(tester, origin: heroinas);

    expect(container.read(lineEtaProvider(outbound)).hasError, isTrue);
    await leave(tester);
  });
}
