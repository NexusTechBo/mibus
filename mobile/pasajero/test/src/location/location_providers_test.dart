import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/location/geo.dart';
import 'package:mibus_pasajero/src/location/location_gateway.dart';
import 'package:mibus_pasajero/src/location/location_providers.dart';

import '../fakes.dart';
import '../provider_harness.dart';

void main() {
  late AppHarness harness;
  late ProviderContainer container;

  AppHarness withAccess(LocationAccess access) =>
      harness = AppHarness(location: FakeLocationGateway(access: access));

  setUp(() => harness = AppHarness());

  Future<void> settle(WidgetTester tester) async {
    for (var i = 0; i < 5; i++) {
      await tester.pump();
    }
  }

  Future<void> start(WidgetTester tester) async {
    container = await harness.mountContainer(tester);
    container.listen(searchOriginProvider, (_, _) {});
    await settle(tester);
  }

  PassengerLocation location() => container.read(passengerLocationProvider);

  testWidgets('is unknown until the first fix arrives', (tester) async {
    await start(tester);
    expect(location(), isA<LocationUnknown>());
    expect(container.read(searchOriginProvider), isNull);

    harness.location.emit(heroinas, accuracyM: 12);
    await tester.pump();

    final fix = location() as LocationFix;
    expect(fix.point, heroinas);
    expect(fix.approximate, isFalse);
    expect(fix.fix.accuracyM, 12);
    expect(container.read(searchOriginProvider)?.source, OriginSource.location);
    await harness.unmountContainer(tester);
  });

  testWidgets('reports a denied permission', (tester) async {
    withAccess(
      const LocationAccess(permission: LocationPermissionState.denied),
    );
    await start(tester);

    expect(location(), const LocationDenied());
    expect(container.read(searchOriginProvider), isNull);
    await harness.unmountContainer(tester);
  });

  testWidgets('reports a permission denied for good', (tester) async {
    withAccess(
      const LocationAccess(permission: LocationPermissionState.deniedForever),
    );
    await start(tester);

    expect(location(), const LocationDenied(permanently: true));
    await harness.unmountContainer(tester);
  });

  testWidgets('reports the location service turned off', (tester) async {
    withAccess(
      const LocationAccess(
        permission: LocationPermissionState.granted,
        serviceEnabled: false,
      ),
    );
    await start(tester);

    expect(location(), const LocationDenied(serviceDisabled: true));
    await harness.unmountContainer(tester);
  });

  testWidgets('marks an approximate location', (tester) async {
    withAccess(
      const LocationAccess(
        permission: LocationPermissionState.granted,
        precise: false,
      ),
    );
    await start(tester);
    harness.location.emit(heroinas, accuracyM: 1500);
    await tester.pump();

    expect((location() as LocationFix).approximate, isTrue);
    await harness.unmountContainer(tester);
  });

  testWidgets('checks the permission again when coming back to the app', (
    tester,
  ) async {
    withAccess(
      const LocationAccess(permission: LocationPermissionState.denied),
    );
    await start(tester);
    expect(location(), isA<LocationDenied>());

    sendToBackground(tester);
    await settle(tester);
    harness.location.access = const LocationAccess(
      permission: LocationPermissionState.granted,
    );
    bringToForeground(tester);
    await settle(tester);
    harness.location.emit(heroinas);
    await tester.pump();

    expect(location(), isA<LocationFix>());
    await harness.unmountContainer(tester);
  });

  testWidgets('stops listening to the GPS in the background', (tester) async {
    await start(tester);
    expect(harness.location.fixes.hasListener, isTrue);

    sendToBackground(tester);
    await settle(tester);

    expect(harness.location.fixes.hasListener, isFalse);
    await harness.unmountContainer(tester);
  });

  testWidgets('a picked point wins over the location until it is cleared', (
    tester,
  ) async {
    await start(tester);
    harness.location.emit(heroinas);
    await tester.pump();

    container.read(pickedOriginProvider.notifier).pick(plaza14DeSeptiembre);
    expect(
      container.read(searchOriginProvider),
      const SearchOrigin(
        point: plaza14DeSeptiembre,
        source: OriginSource.picked,
      ),
    );

    container.read(pickedOriginProvider.notifier).useMyLocation();
    expect(
      container.read(searchOriginProvider),
      const SearchOrigin(point: heroinas, source: OriginSource.location),
    );
    await harness.unmountContainer(tester);
  });

  group('askOnce', () {
    testWidgets('asks the first time only', (tester) async {
      withAccess(
        const LocationAccess(permission: LocationPermissionState.notDetermined),
      );
      harness.store.values.remove(locationAskedKey);
      await start(tester);

      await container.read(locationPermissionProvider.notifier).askOnce();
      await container.read(locationPermissionProvider.notifier).askOnce();

      expect(harness.location.requests, 1);
      expect(harness.store.values[locationAskedKey], isTrue);
      await harness.unmountContainer(tester);
    });

    testWidgets('does not ask when it was denied for good', (tester) async {
      withAccess(
        const LocationAccess(permission: LocationPermissionState.deniedForever),
      );
      harness.store.values.remove(locationAskedKey);
      await start(tester);

      await container.read(locationPermissionProvider.notifier).askOnce();

      expect(harness.location.requests, 0);
      await harness.unmountContainer(tester);
    });
  });
}
