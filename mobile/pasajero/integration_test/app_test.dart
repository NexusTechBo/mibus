import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:integration_test/integration_test.dart';
import 'package:maplibre_gl/maplibre_gl.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_pasajero/src/alerts/notification_gateway.dart';
import 'package:mibus_pasajero/src/api/public_api.dart';
import 'package:mibus_pasajero/src/app/pasajero_app.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/favorites/favorites.dart';
import 'package:mibus_pasajero/src/location/location_gateway.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';
import 'package:mibus_pasajero/src/realtime/realtime_providers.dart';
import 'package:mibus_pasajero/src/storage/local_store.dart';

import '../test/src/api/fake_http_adapter.dart';
import '../test/src/fakes.dart';

ResponseBody _fakeApi(RequestOptions options) {
  final segments = options.uri.pathSegments;
  return switch (segments) {
    ['public', 'arrivals'] => jsonReply(arrivalsFixture().toJson()),
    ['public', 'lines'] => jsonReply(<Object?>[]),
    ['public', 'lines', _] => jsonReply(
      lineDetailFixture(fares: fareTableJson()).toJson(),
    ),
    ['public', 'lines', _, 'eta'] => jsonReply(etaFixture().toJson()),
    ['public', 'lines', _, 'buses'] => jsonReply(<Object?>[]),
    ['public', 'lines', _, 'fare-quote'] => jsonReply(
      fareQuoteFixture().toJson(),
    ),
    _ => jsonReply({'title': 'No encontrado'}, status: 404),
  };
}

Future<void> _settle(WidgetTester tester, {int seconds = 3}) async {
  for (var i = 0; i < seconds * 4; i++) {
    await tester.pump(const Duration(milliseconds: 250));
  }
}

Future<FakeHttpAdapter> _pumpApp(
  WidgetTester tester, {
  Map<String, Object?> stored = const {},
}) async {
  final adapter = FakeHttpAdapter(_fakeApi);
  final store = MemoryLocalStore()
    ..values[locationAskedKey] = true
    ..values.addAll(stored);
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        miBusApiProvider.overrideWithValue(api.MiBusApi(fakeDio(adapter))),
        liveFeedFactoryProvider.overrideWithValue(FakeLiveFeed.new),
        localStoreProvider.overrideWithValue(MemoryLocalStore()),
        settingsStoreProvider.overrideWithValue(store),
      ],
      child: const PasajeroApp(),
    ),
  );
  await _settle(tester);
  return adapter;
}

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('starts with the fake API and shows the MapLibre map', (
    tester,
  ) async {
    await _pumpApp(tester);

    expect(find.text('MiBus'), findsOneWidget);
    expect(find.byKey(const ValueKey('bus-map')), findsOneWidget);
    expect(find.byType(MapLibreMap), findsOneWidget);
    expect(find.text('Líneas cerca de ti'), findsOneWidget);
    expect(tester.takeException(), isNull);
  });

  testWidgets('reflects the real location permission without prompting', (
    tester,
  ) async {
    final access = await const GeolocatorLocationGateway().check();
    final adapter = await _pumpApp(tester);

    if (!access.granted) {
      expect(find.byKey(const ValueKey('allow-location')), findsOneWidget);
      expect(
        adapter.requests.where((r) => r.path.contains('arrivals')),
        isEmpty,
      );
      return;
    }
    await _settle(tester, seconds: 10);
    final waiting = find.text('Buscando tu ubicación…').evaluate().isNotEmpty;
    final listed = find
        .byKey(const ValueKey('nearby-$line105'))
        .evaluate()
        .isNotEmpty;
    expect(waiting || listed, isTrue);
  });

  testWidgets('shows the fares of the last line through the generated client', (
    tester,
  ) async {
    final adapter = await _pumpApp(
      tester,
      stored: {lastViewedLineKey: line105},
    );
    final container = ProviderScope.containerOf(
      tester.element(find.byType(PasajeroApp)),
    );
    container.read(routerProvider).go(AppRoutes.fares);
    await _settle(tester);

    expect(find.text('Línea 105 · Cala Cala – La Cancha'), findsOneWidget);
    expect(find.text('Bs 3,00'), findsOneWidget);
    expect(
      adapter.requests.any((r) => r.path == '/public/lines/$line105'),
      isTrue,
    );
  });

  testWidgets('schedules and cancels a local notification', (tester) async {
    final gateway = LocalNotificationGateway();
    const id = 9105;

    await gateway.schedule(
      id: id,
      at: DateTime.now().toUtc().add(const Duration(minutes: 10)),
      title: 'Línea 105 · hacia La Cancha',
      body: 'La 105 llegaría en ~3 min',
    );
    expect(await gateway.pendingIds(), contains(id));
    expect(await gateway.isPending(id), isTrue);

    await gateway.cancel(id);
    expect(await gateway.isPending(id), isFalse);
  });
}
