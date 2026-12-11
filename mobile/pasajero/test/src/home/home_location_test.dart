import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/home/arrivals_provider.dart';
import 'package:mibus_pasajero/src/location/geo.dart';
import 'package:mibus_pasajero/src/location/location_gateway.dart';

import '../fakes.dart';

const GeoPoint precise = (lat: -17.3920493, lng: -66.1560517);

const GeoPoint pickedPoint = (lat: -17.37851, lng: -66.16249);

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  AppHarness withAccess(LocationAccess access) =>
      harness = AppHarness(location: FakeLocationGateway(access: access));

  group('location states', () {
    testWidgets('a permission denied for good offers the settings', (
      tester,
    ) async {
      withAccess(
        const LocationAccess(permission: LocationPermissionState.deniedForever),
      );
      await harness.pumpApp(tester);

      expect(
        find.text(
          'Permite el acceso a tu ubicación para ver las líneas cerca de ti.',
        ),
        findsOneWidget,
      );
      expect(find.text('Abrir ajustes'), findsOneWidget);
      expect(find.text('Buscar en esta zona'), findsOneWidget);
      expect(harness.mapView.last.config.center, plaza14DeSeptiembre);
      expect(harness.repository.count('arrivals:'), 0);
      await harness.unmount(tester);
    });

    testWidgets('the location turned off asks to turn it on', (tester) async {
      withAccess(
        const LocationAccess(
          permission: LocationPermissionState.granted,
          serviceEnabled: false,
        ),
      );
      await harness.pumpApp(tester);

      expect(
        find.text(
          'Enciende la ubicación del celular para ver las líneas cerca de ti.',
        ),
        findsOneWidget,
      );
      expect(find.text('Abrir ajustes'), findsOneWidget);
      await harness.unmount(tester);
    });

    testWidgets('an approximate location shows the precise location notice', (
      tester,
    ) async {
      withAccess(
        const LocationAccess(
          permission: LocationPermissionState.granted,
          precise: false,
        ),
      );
      await harness.pumpApp(tester);
      harness.location.emit(heroinas, accuracyM: 1500);
      await tester.pumpAndSettle();

      expect(find.byKey(const ValueKey('approximate-notice')), findsOneWidget);
      expect(
        find.text(
          'Activa la ubicación precisa para ver las líneas cerca de ti',
        ),
        findsOneWidget,
      );
      await harness.unmount(tester);
    });

    testWidgets(
      'an approximate location is used as the origin with the notice',
      (tester) async {
        withAccess(
          const LocationAccess(
            permission: LocationPermissionState.granted,
            precise: false,
          ),
        );
        await harness.pumpApp(tester);
        harness.location.emit(heroinas, accuracyM: 1500);
        await tester.pumpAndSettle();

        expect(harness.repository.count('arrivals:'), 1);
        expect(find.byKey(const ValueKey('no-origin')), findsNothing);
        expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);
        expect(
          find.byKey(const ValueKey('approximate-notice')),
          findsOneWidget,
        );
        await harness.unmount(tester);
      },
    );

    testWidgets('a precise location shows no notice', (tester) async {
      await harness.pumpApp(tester);
      harness.location.emit(heroinas);
      await tester.pumpAndSettle();

      expect(find.byKey(const ValueKey('approximate-notice')), findsNothing);
      expect(find.text('Tu ubicación'), findsOneWidget);
      expect(find.text('Buscar en esta zona'), findsNothing);
      await harness.unmount(tester);
    });
  });

  group('picked point', () {
    testWidgets('a long press on the map searches around that point', (
      tester,
    ) async {
      await harness.pumpApp(tester);
      harness.location.emit(heroinas);
      await tester.pumpAndSettle();

      harness.mapView.last.onLongPress!(pickedPoint);
      await tester.pumpAndSettle();

      expect(find.text('Punto elegido'), findsOneWidget);
      expect(harness.repository.calls, contains('arrivals:-17.3785,-66.1625'));
      final marker = harness.mapView.lastBuses.firstWhere(
        (bus) => bus.id == 'picked-origin',
      );
      expect(marker.position, pickedPoint);
      expect(find.text('Buscar en esta zona'), findsOneWidget);

      await tester.tap(find.byKey(const ValueKey('my-location')));
      await tester.pumpAndSettle();

      expect(find.text('Tu ubicación'), findsOneWidget);
      expect(
        harness.mapView.lastBuses.where((bus) => bus.id == 'picked-origin'),
        isEmpty,
      );
      await harness.unmount(tester);
    });

    testWidgets('a long press works without location permission', (
      tester,
    ) async {
      withAccess(
        const LocationAccess(permission: LocationPermissionState.denied),
      );
      await harness.pumpApp(tester);

      harness.mapView.last.onLongPress!(pickedPoint);
      await tester.pumpAndSettle();

      expect(find.byKey(const ValueKey('no-origin')), findsNothing);
      expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);
      await harness.unmount(tester);
    });

    testWidgets('"Buscar en esta zona" uses the center of the map', (
      tester,
    ) async {
      withAccess(
        const LocationAccess(permission: LocationPermissionState.denied),
      );
      await harness.pumpApp(tester);

      harness.mapView.last.onCameraIdle!(pickedPoint);
      await tester.tap(find.byKey(const ValueKey('search-here')));
      await tester.pumpAndSettle();

      expect(find.text('Punto elegido'), findsOneWidget);
      expect(harness.repository.calls, contains('arrivals:-17.3785,-66.1625'));
      await harness.unmount(tester);
    });
  });

  group('arrivals', () {
    testWidgets('rounds the origin to 4 decimals for /arrivals', (
      tester,
    ) async {
      await harness.pumpApp(tester);
      harness.location.emit(precise);
      await tester.pumpAndSettle();

      expect(harness.repository.calls, ['arrivals:-17.392,-66.1561']);
      await harness.unmount(tester);
    });

    testWidgets('a cold start without network shows the saved response', (
      tester,
    ) async {
      harness.store.values[lastArrivalsKey] = ArrivalsData(
        response: arrivalsFixture(),
        origin: heroinas,
        receivedAt: harness.clock.wall.subtract(const Duration(minutes: 5)),
      ).toJson();
      harness.repository.arrivalsError = const ApiProblem();
      await harness.pumpApp(tester);
      harness.location.emit(heroinas);
      await tester.pumpAndSettle();

      expect(find.byKey(const ValueKey('offline-notice')), findsOneWidget);
      expect(find.text('Sin conexión · datos de hace 5 min'), findsOneWidget);
      expect(find.byKey(const ValueKey('nearby-$line105')), findsOneWidget);
      await harness.unmount(tester);
    });

    testWidgets('without network nor a saved response asks to retry', (
      tester,
    ) async {
      harness.repository.arrivalsError = const ApiProblem();
      await harness.pumpApp(tester);
      harness.location.emit(heroinas);
      await tester.pumpAndSettle();

      expect(
        find.text('Sin conexión. Desliza hacia abajo para reintentar.'),
        findsOneWidget,
      );
      await harness.unmount(tester);
    });

    testWidgets('warns when the live location is not available', (
      tester,
    ) async {
      harness.repository.arrivalsResponse = arrivalsFixture(
        liveAvailable: false,
      );
      await harness.pumpApp(tester);
      harness.location.emit(heroinas);
      await tester.pumpAndSettle();

      expect(
        find.text('La ubicación de los buses no está disponible por ahora.'),
        findsOneWidget,
      );
      expect(find.textContaining('min ·'), findsNothing);
      await harness.unmount(tester);
    });

    testWidgets('refreshes every 30 s only while Inicio is visible', (
      tester,
    ) async {
      await harness.pumpApp(tester);
      harness.location.emit(heroinas);
      await tester.pumpAndSettle();
      expect(harness.repository.count('arrivals:'), 1);

      harness.clock.advance(const Duration(seconds: 30));
      await tester.pump(const Duration(seconds: 30));
      await tester.pumpAndSettle();
      expect(harness.repository.count('arrivals:'), 2);

      await tester.tap(find.text('Tarifas').last);
      await tester.pumpAndSettle();
      harness.clock.advance(const Duration(seconds: 90));
      await tester.pump(const Duration(seconds: 90));
      await tester.pumpAndSettle();
      expect(harness.repository.count('arrivals:'), 2);
      await harness.unmount(tester);
    });
  });
}
