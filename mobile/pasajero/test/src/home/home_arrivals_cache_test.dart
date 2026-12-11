import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/home/arrivals_provider.dart';
import 'package:mibus_pasajero/src/location/geo.dart';

import '../fakes.dart';

GeoPoint _north(GeoPoint point, double meters) =>
    (lat: point.lat + meters / 111320, lng: point.lng);

const _serverError =
    'No se pudieron cargar las líneas cercanas. Desliza hacia abajo para reintentar.';

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  void saveArrivals(GeoPoint origin) {
    harness.store.values[lastArrivalsKey] = ArrivalsData(
      response: arrivalsFixture(),
      origin: origin,
      receivedAt: harness.clock.wall.subtract(const Duration(minutes: 5)),
    ).toJson();
  }

  testWidgets('without network ignores a saved response from far away', (
    tester,
  ) async {
    saveArrivals(_north(heroinas, 2500));
    harness.repository.arrivalsError = const ApiProblem();
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    expect(
      find.text('Sin conexión. Desliza hacia abajo para reintentar.'),
      findsOneWidget,
    );
    expect(find.byKey(const ValueKey('nearby-$line105')), findsNothing);
    expect(find.byKey(const ValueKey('offline-notice')), findsNothing);
    await harness.unmount(tester);
  });

  testWidgets('a server error far from the saved response shows the error', (
    tester,
  ) async {
    saveArrivals(_north(heroinas, 2500));
    harness.repository.arrivalsError = const ApiProblem(status: 500);
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    expect(find.text(_serverError), findsOneWidget);
    expect(find.byKey(const ValueKey('nearby-$line105')), findsNothing);
    await harness.unmount(tester);
  });

  testWidgets('a rate limit does not show the saved response as current', (
    tester,
  ) async {
    saveArrivals(heroinas);
    harness.repository.arrivalsError = const ApiProblem(status: 429);
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    expect(find.text(_serverError), findsOneWidget);
    expect(find.byKey(const ValueKey('nearby-$line105')), findsNothing);
    await harness.unmount(tester);
  });

  testWidgets('keeps the last good response in memory, not the stored one', (
    tester,
  ) async {
    saveArrivals(_north(heroinas, 5000));
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);

    harness.repository.arrivalsError = const ApiProblem();
    harness.location.emit(_north(heroinas, 3000));
    await tester.pumpAndSettle();

    expect(
      find.text('Sin conexión. Desliza hacia abajo para reintentar.'),
      findsOneWidget,
    );

    harness.location.emit(_north(heroinas, 400));
    await tester.pumpAndSettle();

    expect(find.byKey(const ValueKey('offline-notice')), findsOneWidget);
    expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);
    expect(find.textContaining('3 min'), findsNothing);
    expect(find.textContaining('— · a 120 m'), findsOneWidget);
    await harness.unmount(tester);
  });
}
