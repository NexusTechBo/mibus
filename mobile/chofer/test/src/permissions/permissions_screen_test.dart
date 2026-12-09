import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/app/providers.dart';
import 'package:mibus_chofer/src/app/theme.dart';
import 'package:mibus_chofer/src/device/device_identity.dart';
import 'package:mibus_chofer/src/permissions/permission_gateway.dart';
import 'package:mibus_chofer/src/permissions/permission_providers.dart';
import 'package:mibus_chofer/src/permissions/permissions_refresh_on_resume.dart';
import 'package:mibus_chofer/src/permissions/permissions_screen.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';

import 'fakes.dart';

final _continue = find.byKey(const ValueKey('permission-continue'));
final _skip = find.byKey(const ValueKey('permission-skip'));
final _openSettings = find.byKey(const ValueKey('permission-open-settings'));

Finder _step(String name) => find.byKey(ValueKey('permission-step-$name'));

void main() {
  late FakePermissionGateway gateway;
  late LocalDb db;
  late ProviderContainer container;

  setUp(() {
    gateway = FakePermissionGateway();
    db = LocalDb.inMemory();
  });

  tearDown(() => db.close());

  Future<void> pumpScreen(
    WidgetTester tester, {
    String? manufacturer = 'Xiaomi',
    bool onboarded = false,
    Size size = const Size(412, 892),
    double textScale = 1,
  }) async {
    tester.view.physicalSize = size;
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    if (onboarded) {
      KeyValueStore(db)
          .write(OnboardingController.completedAtKey, '2026-12-01T12:00:00Z');
    }
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          localDbProvider.overrideWithValue(db),
          deviceIdentityProvider.overrideWithValue(
            DeviceIdentity(
              deviceId: 'device-1',
              manufacturer: manufacturer,
              model: 'M2101K7AG',
            ),
          ),
          permissionGatewayProvider.overrideWithValue(gateway),
        ],
        child: MaterialApp(
          theme: buildChoferTheme(),
          builder: (context, child) => MediaQuery(
            data: MediaQuery.of(context)
                .copyWith(textScaler: TextScaler.linear(textScale)),
            child: child!,
          ),
          home: const PermissionsRefreshOnResume(child: PermissionsScreen()),
        ),
      ),
    );
    await tester.pump();
    await tester.pump();
    container = ProviderScope.containerOf(
      tester.element(find.byType(PermissionsScreen)),
    );
  }

  Future<void> tapAndSettle(WidgetTester tester, Finder finder) async {
    await tester.ensureVisible(finder);
    await tester.tap(finder);
    await tester.pump();
    await tester.pump();
  }

  group('PermissionsScreen location', () {
    testWidgets('explains the location step with a big Continuar and no '
        'Ahora no', (tester) async {
      gateway.access = LocationAccess.denied;

      await pumpScreen(tester);

      expect(_step('location'), findsOneWidget);
      expect(find.text('Tu ubicación'), findsOneWidget);
      expect(
        find.textContaining('«Mientras la app está en uso»'),
        findsOneWidget,
      );
      expect(find.text('Continuar'), findsOneWidget);
      expect(_skip, findsNothing);
    });

    testWidgets('Continuar asks for location and moves on when granted', (
      tester,
    ) async {
      gateway
        ..access = LocationAccess.denied
        ..notifications = false
        ..onRequestLocation = (() => LocationAccess.whileInUse);
      await pumpScreen(tester);

      await tapAndSettle(tester, _continue);

      expect(gateway.calls, ['requestLocation']);
      expect(_step('notifications'), findsOneWidget);
      expect(find.text('Notificaciones'), findsOneWidget);
    });

    testWidgets('stays and warns when location is still denied', (
      tester,
    ) async {
      gateway.access = LocationAccess.denied;
      await pumpScreen(tester);

      await tapAndSettle(tester, _continue);

      expect(_step('location'), findsOneWidget);
      expect(
        find.text(
          'Sin permiso de ubicación MiBus no puede compartir tu recorrido.',
        ),
        findsOneWidget,
      );
    });

    testWidgets('denied forever sends the driver to the app settings', (
      tester,
    ) async {
      gateway.access = LocationAccess.deniedForever;
      await pumpScreen(tester);

      expect(find.text('Activa tu ubicación'), findsOneWidget);
      expect(find.text('Abrir ajustes'), findsOneWidget);

      await tapAndSettle(tester, _continue);

      expect(gateway.calls, ['openAppSettings']);
    });
  });

  group('PermissionsScreen precise location', () {
    testWidgets('asks for the precise location when it is approximate', (
      tester,
    ) async {
      gateway.precise = false;

      await pumpScreen(tester, onboarded: true);

      expect(_step('preciseLocation'), findsOneWidget);
      expect(find.text('Ubicación precisa'), findsOneWidget);
      expect(find.textContaining('ubicación aproximada'), findsOneWidget);
      expect(_skip, findsNothing);
    });

    testWidgets('opens the settings and warns when it stays approximate', (
      tester,
    ) async {
      gateway.precise = false;
      await pumpScreen(tester, onboarded: true);

      await tapAndSettle(tester, _continue);

      expect(gateway.calls, ['requestLocation', 'openAppSettings']);
      expect(_step('preciseLocation'), findsOneWidget);
      expect(find.textContaining('sigue en «aproximada»'), findsOneWidget);
    });

    testWidgets('refreshes when the driver comes back from the settings', (
      tester,
    ) async {
      gateway.precise = false;
      await pumpScreen(tester);
      expect(_step('preciseLocation'), findsOneWidget);

      gateway
        ..precise = true
        ..notifications = false;
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pump();
      await tester.pump();

      expect(_step('notifications'), findsOneWidget);
    });
  });

  group('PermissionsScreen optional steps', () {
    testWidgets('Continuar on notifications asks and moves on even if '
        'denied', (tester) async {
      gateway
        ..notifications = false
        ..ignoringBattery = false;
      await pumpScreen(tester);
      expect(_skip, findsOneWidget);

      await tapAndSettle(tester, _continue);

      expect(gateway.calls, ['requestNotifications']);
      expect(_step('batteryOptimization'), findsOneWidget);
      expect(find.text('Batería'), findsOneWidget);
    });

    testWidgets('Ahora no skips without asking', (tester) async {
      gateway
        ..notifications = false
        ..ignoringBattery = false;
      await pumpScreen(tester);

      await tapAndSettle(tester, _skip);
      expect(_step('batteryOptimization'), findsOneWidget);
      await tapAndSettle(tester, find.text('Ahora no'));

      expect(gateway.calls, isEmpty);
      expect(_step('manufacturerSettings'), findsOneWidget);
    });

    testWidgets('Continuar on battery asks to ignore the optimization', (
      tester,
    ) async {
      gateway.ignoringBattery = false;
      await pumpScreen(tester);
      expect(_step('batteryOptimization'), findsOneWidget);

      await tapAndSettle(tester, _continue);

      expect(gateway.calls, ['requestIgnoreBatteryOptimizations']);
      expect(_step('manufacturerSettings'), findsOneWidget);
    });

    testWidgets('shows the Xiaomi guide with a button to open the settings', (
      tester,
    ) async {
      await pumpScreen(tester);

      expect(_step('manufacturerSettings'), findsOneWidget);
      expect(find.text('Ajustes de tu celular Xiaomi'), findsOneWidget);
      expect(find.textContaining('«Inicio automático»'), findsOneWidget);
      expect(find.text('1.'), findsOneWidget);
      expect(find.text('Abrir ajustes de la app'), findsOneWidget);
      expect(_skip, findsNothing);

      await tapAndSettle(tester, _openSettings);

      expect(gateway.calls, ['openAppSettings']);
      expect(_step('manufacturerSettings'), findsOneWidget);
    });

    testWidgets('shows the Samsung guide on a Samsung', (tester) async {
      await pumpScreen(tester, manufacturer: 'samsung');

      expect(find.text('Ajustes de tu celular Samsung'), findsOneWidget);
      expect(find.textContaining('«Apps nunca en suspensión»'), findsOneWidget);
    });

    testWidgets('shows the generic guide on an unknown brand', (tester) async {
      await pumpScreen(tester, manufacturer: 'Nokia');

      expect(find.text('Ajustes de batería del celular'), findsOneWidget);
      expect(find.textContaining('«No optimizar»'), findsOneWidget);
    });

    testWidgets('ends with the force stop warning and completes the '
        'onboarding', (tester) async {
      await pumpScreen(tester);

      await tapAndSettle(tester, _continue);
      expect(_step('forceStopWarning'), findsOneWidget);
      expect(find.text('No detengas MiBus'), findsOneWidget);
      expect(find.textContaining('«Forzar detención»'), findsOneWidget);
      expect(find.text('Entendido'), findsOneWidget);
      expect(_skip, findsNothing);

      await tapAndSettle(tester, _continue);

      expect(container.read(onboardingProvider), isTrue);
      expect(
        KeyValueStore(db).read(OnboardingController.completedAtKey),
        isNotNull,
      );
      expect(gateway.calls, isEmpty);
    });

    testWidgets('after the onboarding there is no optional step', (
      tester,
    ) async {
      gateway
        ..notifications = false
        ..ignoringBattery = false;

      await pumpScreen(tester, onboarded: true);

      expect(_continue, findsNothing);
      expect(find.byType(CircularProgressIndicator), findsOneWidget);
    });
  });

  testWidgets('the manufacturer step fits 360×640 with large text', (
    tester,
  ) async {
    await pumpScreen(
      tester,
      manufacturer: 'TECNO',
      size: const Size(360, 640),
      textScale: 1.3,
    );

    expect(tester.takeException(), isNull);
    expect(find.text('Continuar'), findsOneWidget);
    expect(find.text('Abrir ajustes de la app'), findsOneWidget);
  });
}
