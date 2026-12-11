import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/home/arrivals_provider.dart';
import 'package:mibus_pasajero/src/location/geo.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';

import '../fakes.dart';
import '../provider_harness.dart';

GeoPoint north(GeoPoint from, double meters) =>
    (lat: from.lat + meters / 111195, lng: from.lng);

SearchOrigin located(GeoPoint point, {bool approximate = false}) =>
    SearchOrigin(
      point: point,
      source: OriginSource.location,
      approximate: approximate,
    );

SearchOrigin picked(GeoPoint point) =>
    SearchOrigin(point: point, source: OriginSource.picked);

void main() {
  group('shouldMoveArrivalsOrigin', () {
    test('moves the location origin only after more than 150 m', () {
      expect(
        shouldMoveArrivalsOrigin(
          located(heroinas),
          located(north(heroinas, 140)),
        ),
        isFalse,
      );
      expect(
        shouldMoveArrivalsOrigin(
          located(heroinas),
          located(north(heroinas, 160)),
        ),
        isTrue,
      );
    });

    test('moves when the origin appears, disappears or changes source', () {
      expect(shouldMoveArrivalsOrigin(null, located(heroinas)), isTrue);
      expect(shouldMoveArrivalsOrigin(located(heroinas), null), isTrue);
      expect(shouldMoveArrivalsOrigin(null, null), isFalse);
      expect(
        shouldMoveArrivalsOrigin(located(heroinas), picked(heroinas)),
        isTrue,
      );
      expect(
        shouldMoveArrivalsOrigin(
          located(heroinas),
          located(heroinas, approximate: true),
        ),
        isTrue,
      );
    });

    test('a picked point moves on any change', () {
      expect(
        shouldMoveArrivalsOrigin(picked(heroinas), picked(north(heroinas, 10))),
        isTrue,
      );
      expect(
        shouldMoveArrivalsOrigin(picked(heroinas), picked(heroinas)),
        isFalse,
      );
    });
  });

  group('ArrivalsData', () {
    test('round-trips through JSON as offline data', () {
      final data = ArrivalsData(
        response: arrivalsFixture(),
        origin: heroinas,
        receivedAt: DateTime.utc(2026, 12, 10, 13, 55),
      );

      final restored = ArrivalsData.tryFromJson(data.toJson());

      expect(restored, isNotNull);
      expect(restored!.offline, isTrue);
      expect(restored.origin, heroinas);
      expect(restored.receivedAt, DateTime.utc(2026, 12, 10, 13, 55));
      expect(restored.response.lines.single.code, '105');
    });

    test('ignores corrupt JSON', () {
      expect(ArrivalsData.tryFromJson(null), isNull);
      expect(ArrivalsData.tryFromJson('roto'), isNull);
      expect(ArrivalsData.tryFromJson({'lat': 1, 'lng': 2}), isNull);
      expect(
        ArrivalsData.tryFromJson({
          'lat': -17.39,
          'lng': -66.15,
          'receivedAt': '2026-12-10T14:00:00Z',
          'body': {'lines': 'no es una lista'},
        }),
        isNull,
      );
    });
  });

  group('arrivalsOriginProvider', () {
    late AppHarness harness;

    setUp(() => harness = AppHarness());

    testWidgets('follows the location only after moving more than 150 m', (
      tester,
    ) async {
      final container = await harness.mountContainer(tester);
      container.listen(arrivalsOriginProvider, (_, _) {});
      for (var i = 0; i < 5; i++) {
        await tester.pump();
      }
      harness.location.emit(heroinas);
      await tester.pump();
      expect(container.read(arrivalsOriginProvider)?.point, heroinas);

      harness.location.emit(north(heroinas, 120));
      await tester.pump();
      expect(container.read(arrivalsOriginProvider)?.point, heroinas);

      harness.location.emit(north(heroinas, 200));
      await tester.pump();
      expect(
        container.read(arrivalsOriginProvider)?.point,
        north(heroinas, 200),
      );
      await harness.unmountContainer(tester);
    });

    testWidgets('a picked point replaces the location at once', (tester) async {
      final container = await harness.mountContainer(tester);
      container.listen(arrivalsOriginProvider, (_, _) {});
      harness.location.emit(heroinas);
      await tester.pump();

      container.read(pickedOriginProvider.notifier).pick(north(heroinas, 20));
      await tester.pump();

      final origin = container.read(arrivalsOriginProvider);
      expect(origin?.source, OriginSource.picked);
      expect(origin?.point, north(heroinas, 20));
      await harness.unmountContainer(tester);
    });
  });

  group('arrivalsProvider', () {
    late AppHarness harness;
    late ProviderContainer container;

    setUp(() => harness = AppHarness());

    Future<void> settle(WidgetTester tester) async {
      for (var i = 0; i < 5; i++) {
        await tester.pump();
      }
    }

    Future<void> start(
      WidgetTester tester, {
      String path = AppRoutes.map,
    }) async {
      container = await harness.mountContainer(tester, path: path);
      container.listen(arrivalsProvider(heroinas), (_, _) {});
      await settle(tester);
    }

    Future<void> wait(WidgetTester tester, Duration duration) async {
      harness.clock.advance(duration);
      await tester.pump(duration);
      await settle(tester);
    }

    AsyncValue<ArrivalsData> read() =>
        container.read(arrivalsProvider(heroinas));

    int calls() => harness.repository.count('arrivals:');

    testWidgets('fetches and saves the last response', (tester) async {
      await start(tester);

      expect(calls(), 1);
      expect(read().value?.offline, isFalse);
      final saved = ArrivalsData.tryFromJson(
        harness.store.values[lastArrivalsKey],
      );
      expect(saved?.origin, heroinas);
      expect(saved?.receivedAt, harness.clock.wall);
      await harness.unmountContainer(tester);
    });

    testWidgets('refreshes every 30 s while Inicio is visible', (tester) async {
      await start(tester);

      await wait(tester, const Duration(seconds: 29));
      expect(calls(), 1);
      await wait(tester, const Duration(seconds: 1));
      expect(calls(), 2);
      await wait(tester, const Duration(seconds: 30));
      expect(calls(), 3);
      await harness.unmountContainer(tester);
    });

    testWidgets('does not refresh while another tab is on screen', (
      tester,
    ) async {
      await start(tester);

      harness.go(AppRoutes.lines);
      await wait(tester, const Duration(seconds: 95));
      expect(calls(), 1);

      harness.go(AppRoutes.map);
      await settle(tester);
      expect(calls(), 2);

      await wait(tester, const Duration(seconds: 30));
      expect(calls(), 3);
      await harness.unmountContainer(tester);
    });

    testWidgets('coming back before 30 s waits for the next turn', (
      tester,
    ) async {
      await start(tester);

      harness.go(AppRoutes.fares);
      await wait(tester, const Duration(seconds: 10));
      harness.go(AppRoutes.map);
      await settle(tester);
      expect(calls(), 1);
      await harness.unmountContainer(tester);
    });

    testWidgets('does not refresh in the background', (tester) async {
      await start(tester);

      sendToBackground(tester);
      await wait(tester, const Duration(seconds: 90));
      expect(calls(), 1);

      bringToForeground(tester);
      await settle(tester);
      expect(calls(), 2);
      await harness.unmountContainer(tester);
    });

    testWidgets('a cold start without network uses the saved response nearby', (
      tester,
    ) async {
      harness.store.values[lastArrivalsKey] = ArrivalsData(
        response: arrivalsFixture(),
        origin: north(heroinas, 1500),
        receivedAt: harness.clock.wall.subtract(const Duration(minutes: 5)),
      ).toJson();
      harness.repository.arrivalsError = const ApiProblem();

      await start(tester);

      final data = read().value;
      expect(data, isNotNull);
      expect(data!.offline, isTrue);
      expect(data.response.lines.single.code, '105');
      await harness.unmountContainer(tester);
    });

    testWidgets(
      'a cold start without network ignores a response farther than 2 km',
      (tester) async {
        harness.store.values[lastArrivalsKey] = ArrivalsData(
          response: arrivalsFixture(),
          origin: north(heroinas, 2500),
          receivedAt: harness.clock.wall,
        ).toJson();
        harness.repository.arrivalsError = const ApiProblem();

        await start(tester);

        expect(read().hasError, isTrue);
        await harness.unmountContainer(tester);
      },
    );

    testWidgets(
      'a server error on a cold start does not use the saved response',
      (tester) async {
        harness.store.values[lastArrivalsKey] = ArrivalsData(
          response: arrivalsFixture(),
          origin: heroinas,
          receivedAt: harness.clock.wall,
        ).toJson();
        harness.repository.arrivalsError = const ApiProblem(status: 500);

        await start(tester);

        expect(read().hasError, isTrue);
        await harness.unmountContainer(tester);
      },
    );

    testWidgets('a failed refresh keeps the previous data', (tester) async {
      await start(tester);
      final first = read().value!;

      harness.repository.arrivalsError = const ApiProblem();
      await wait(tester, const Duration(seconds: 30));
      expect(read().value?.offline, isTrue);
      expect(read().value?.receivedAt, first.receivedAt);

      harness.repository.arrivalsError = const ApiProblem(status: 500);
      await wait(tester, const Duration(seconds: 30));
      expect(read().hasError, isFalse);
      expect(read().value?.receivedAt, first.receivedAt);
      await harness.unmountContainer(tester);
    });
  });
}
