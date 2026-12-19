import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/app/chofer_app.dart';
import 'package:mibus_chofer/src/app/providers.dart';
import 'package:mibus_chofer/src/auth/auth_controller.dart';
import 'package:mibus_chofer/src/auth/auth_repository.dart';
import 'package:mibus_chofer/src/auth/login_controller.dart';
import 'package:mibus_chofer/src/auth/login_screen.dart';
import 'package:mibus_chofer/src/auth/session_store.dart';
import 'package:mibus_chofer/src/auth/tenant_screen.dart';
import 'package:mibus_chofer/src/auth/token_refresher.dart';
import 'package:mibus_chofer/src/device/device_checks.dart';
import 'package:mibus_chofer/src/device/device_identity.dart';
import 'package:mibus_chofer/src/permissions/permission_providers.dart';
import 'package:mibus_chofer/src/shift/assignment_provider.dart';
import 'package:mibus_chofer/src/shift/en_route_screen.dart';
import 'package:mibus_chofer/src/shift/start_shift_screen.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';
import 'package:mibus_chofer/src/tracking/sqlite_position_queue.dart';
import 'package:mibus_chofer/src/tracking/tracking_providers.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import '../permissions/fakes.dart';
import '../tracking/fakes.dart';
import 'fakes.dart';

typedef _Route = FakeReply Function(Map<String, Object?>? body);

final class _FakeAdapter implements HttpClientAdapter {
  final Map<String, _Route> routes = {};
  final List<(String, Map<String, Object?>?)> calls = [];

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    final key = '${options.method} ${options.uri.path}';
    final raw = options.data;
    final body = switch (raw) {
      final String text when text.isNotEmpty =>
        jsonDecode(text) as Map<String, Object?>,
      final Map<Object?, Object?> map =>
        jsonDecode(jsonEncode(map)) as Map<String, Object?>,
      _ => null,
    };
    calls.add((key, body));
    final route = routes[key];
    final reply = route == null ? const FakeReply(404) : route(body);
    return ResponseBody.fromString(
      reply.body == null ? '' : jsonEncode(reply.body),
      reply.status,
      headers: {
        Headers.contentTypeHeader: ['application/json'],
        for (final MapEntry(:key, :value) in reply.headers.entries)
          key: [value],
      },
    );
  }

  @override
  void close({bool force = false}) {}
}

DriverAssignmentResponse _assignment({bool activeShift = false}) =>
    DriverAssignmentResponse.fromJson({
      'driver': {
        'name': 'Carlos Mamani Quispe',
        'licenseExpiresOn': '2027-06-30',
        'licenseExpiringSoon': false,
        'licenseExpired': false,
      },
      'activeShift': activeShift
          ? {
              'id': 'shift-1',
              'status': 'Active',
              'bus': {
                'id': 'bus-1',
                'internalNumber': '27',
                'plate': '9002XYZ',
              },
              'line': {'id': 'line-1', 'code': '105', 'name': 'Línea 105'},
              'startedAt': '2026-12-04T12:00:00Z',
              'endedAt': null,
              'currentTrip': null,
              'tripCount': 1,
              'occupancy': null,
              'routeEnds': <Object?>[],
            }
          : null,
      'suggestedBus': {
        'id': 'bus-2',
        'internalNumber': '12',
        'plate': '9001XYZ',
        'lineId': 'line-1',
        'lineCode': '105',
        'inShift': false,
        'routeEnds': <Object?>[],
      },
    });

final class _FakeHealthProbe implements HealthProbe {
  @override
  Future<ConnectionCheck> check() async =>
      const ConnectionCheck(reachable: true, clockSkew: Duration.zero);
}

final class _FakeBatteryReader implements BatteryReader {
  @override
  Future<BatteryCheck?> read() async =>
      const BatteryCheck(level: 80, charging: false);
}

void main() {
  late _FakeAdapter adapter;
  late MemorySecureStore secure;
  late LocalDb db;
  late ProviderContainer container;
  late int trackingStops;
  int? pendingWhenTrackingStopped;

  setUp(() {
    adapter = _FakeAdapter();
    secure = MemorySecureStore();
    db = LocalDb.inMemory();
    KeyValueStore(db)
        .write(OnboardingController.completedAtKey, '2026-12-01T12:00:00Z');
    trackingStops = 0;
    pendingWhenTrackingStopped = null;
  });

  tearDown(() => db.close());

  Future<void> pumpApp(
    WidgetTester tester, {
    bool activeShift = false,
    bool assignmentFails = false,
    Size size = const Size(412, 892),
  }) async {
    tester.view.physicalSize = size;
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final dio = Dio(BaseOptions(baseUrl: 'http://mibus.test'))
      ..httpClientAdapter = adapter;
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          localDbProvider.overrideWithValue(db),
          deviceIdentityProvider.overrideWithValue(
            const DeviceIdentity(
              deviceId: 'device-1',
              manufacturer: 'samsung',
              model: 'SM-A055M',
            ),
          ),
          secureStoreProvider.overrideWithValue(secure),
          publicDioProvider.overrideWithValue(dio),
          assignmentProvider.overrideWith(
            (ref) async => assignmentFails
                ? throw const ApiProblem(status: 500)
                : _assignment(activeShift: activeShift),
          ),
          stopTrackingProvider.overrideWithValue(() async {
            trackingStops++;
            pendingWhenTrackingStopped = SqlitePositionQueue.pendingFor(
              db,
              'driver-1',
            );
          }),
          permissionGatewayProvider.overrideWithValue(FakePermissionGateway()),
          trackingBridgeProvider.overrideWithValue(FakeTrackingBridge()),
          healthProbeProvider.overrideWithValue(_FakeHealthProbe()),
          batteryReaderProvider.overrideWithValue(_FakeBatteryReader()),
        ],
        child: const ChoferApp(),
      ),
    );
    await tester.pumpAndSettle();
    container = ProviderScope.containerOf(
      tester.element(find.byType(ChoferApp)),
    );
  }

  Future<void> enterCredentials(
    WidgetTester tester, {
    String ci = '7000001',
    String pin = '111111',
  }) async {
    await tester.enterText(find.byKey(const ValueKey('login-ci')), ci);
    for (final digit in pin.split('')) {
      await tester.tap(find.byKey(ValueKey('pin-key-$digit')));
    }
    await tester.pump();
  }

  Future<void> submit(WidgetTester tester) async {
    await tester.ensureVisible(find.byKey(const ValueKey('login-submit')));
    await tester.tap(find.byKey(const ValueKey('login-submit')));
    await tester.pumpAndSettle();
  }

  void loginReplies(FakeReply reply) =>
      adapter.routes['POST /driver/auth/login'] = (_) => reply;

  FakeReply success() => FakeReply(
    200,
    sessionJson(accessToken: 'access-1', refreshToken: 'refresh-1'),
  );

  FilledButton submitButton(WidgetTester tester) => tester.widget<FilledButton>(
    find.descendant(
      of: find.byKey(const ValueKey('login-submit')),
      matching: find.byType(FilledButton),
    ),
  );

  group('startup', () {
    testWidgets('without a session it opens the login', (tester) async {
      await pumpApp(tester);

      expect(find.byType(LoginScreen), findsOneWidget);
    });

    testWidgets('with a stored session it opens start shift', (tester) async {
      await SessionStore(secure).write(sessionWith());

      await pumpApp(tester);

      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(find.text('Hola, Carlos'), findsOneWidget);
      expect(find.text('Línea 105 · Central de prueba'), findsOneWidget);
      expect(find.text('Interno 12'), findsOneWidget);
    });
  });

  group('LoginScreen', () {
    testWidgets('enables Ingresar only with a CI and the 6 PIN digits', (
      tester,
    ) async {
      await pumpApp(tester);
      expect(submitButton(tester).onPressed, isNull);

      await enterCredentials(tester, pin: '11111');
      expect(submitButton(tester).onPressed, isNull);
      expect(find.bySemanticsLabel('PIN: 5 de 6 dígitos'), findsOneWidget);

      await tester.tap(find.byKey(const ValueKey('pin-key-1')));
      await tester.pump();
      expect(submitButton(tester).onPressed, isNotNull);

      await tester.tap(find.byKey(const ValueKey('pin-backspace')));
      await tester.pump();
      expect(submitButton(tester).onPressed, isNull);
    });

    testWidgets('keys and the main button are big enough to tap', (
      tester,
    ) async {
      await pumpApp(tester);

      for (final key in ['pin-key-1', 'pin-key-0', 'pin-backspace']) {
        expect(
          tester.getSize(find.byKey(ValueKey(key))).height,
          greaterThanOrEqualTo(72),
        );
      }
      expect(
        tester.getSize(find.byKey(const ValueKey('login-submit'))).height,
        greaterThanOrEqualTo(80),
      );
    });

    testWidgets('on a tall screen the PIN pad and Ingresar sit at the bottom', (
      tester,
    ) async {
      await pumpApp(tester, size: const Size(412, 1000));

      final submitBottom = tester
          .getBottomLeft(find.byKey(const ValueKey('login-submit')))
          .dy;
      final ciBottom = tester
          .getBottomLeft(find.byKey(const ValueKey('login-ci')))
          .dy;
      final padTop = tester
          .getTopLeft(find.byKey(const ValueKey('pin-key-1')))
          .dy;

      expect(submitBottom, closeTo(1000 - 24, 1));
      expect(padTop - ciBottom, greaterThan(100));
    });

    testWidgets('a correct login saves the session and opens start shift', (
      tester,
    ) async {
      loginReplies(success());
      await pumpApp(tester);

      await enterCredentials(tester, ci: ' 7000001 lp ');
      await submit(tester);

      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(adapter.calls.single.$2, {
        'ci': '7000001LP',
        'pin': '111111',
        'deviceId': 'device-1',
        'deviceModel': 'Samsung SM-A055M',
      });
      expect(await SessionStore(secure).read(), isNotNull);
      expect(
        container.read(authRepositoryProvider).recentDrivers().single.ci,
        '7000001LP',
      );
    });

    for (final (reply, message) in [
      (
        FakeReply.problem(401, 'invalid-credentials'),
        'CI o PIN incorrecto. Tras varios intentos la cuenta se bloquea 15 '
            'minutos.',
      ),
      (
        FakeReply.problem(403, 'device-not-linked'),
        'Este celular no está vinculado a tu cuenta. Pide a la central que '
            'desvincule el anterior.',
      ),
      (
        FakeReply.problem(403, 'driver-suspended'),
        'Tu cuenta está suspendida. Habla con la central.',
      ),
      (
        FakeReply.problem(403, 'tenant-suspended'),
        'La central está suspendida en MiBus.',
      ),
      (
        FakeReply.problem(
          429,
          'too-many-requests',
          headers: {'retry-after': '30'},
        ),
        'Demasiados intentos. Espera 30 s.',
      ),
    ]) {
      testWidgets('shows the message for ${(reply.body as Map)['type']}', (
        tester,
      ) async {
        loginReplies(reply);
        await pumpApp(tester);

        await enterCredentials(tester);
        await submit(tester);

        expect(find.byType(LoginScreen), findsOneWidget);
        expect(find.text(message), findsOneWidget);
        expect(find.bySemanticsLabel('PIN: 0 de 6 dígitos'), findsOneWidget);
        expect(secure.values, isEmpty);
      });
    }

    testWidgets('a session that cannot be saved fails without signing in', (
      tester,
    ) async {
      loginReplies(success());
      await pumpApp(tester);
      secure.writeError = PlatformException(code: 'keystore');

      await enterCredentials(tester);
      await submit(tester);

      expect(find.byType(LoginScreen), findsOneWidget);
      expect(find.text(AuthRepository.saveFailedMessage), findsOneWidget);
      expect(submitButton(tester).onPressed, isNull);
      expect(container.read(authControllerProvider), isA<SignedOut>());
      expect(container.read(loginControllerProvider).busy, isFalse);
    });

    testWidgets('failing to remember the driver does not block the login', (
      tester,
    ) async {
      loginReplies(success());
      await pumpApp(tester);
      db.db.execute('DROP TABLE kv');

      await enterCredentials(tester);
      await submit(tester);

      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(await SessionStore(secure).read(), isNotNull);
    });

    testWidgets('typing again hides the error', (tester) async {
      loginReplies(FakeReply.problem(401, 'invalid-credentials'));
      await pumpApp(tester);
      await enterCredentials(tester);
      await submit(tester);
      expect(find.textContaining('CI o PIN incorrecto'), findsOneWidget);

      await tester.tap(find.byKey(const ValueKey('pin-key-2')));
      await tester.pump();

      expect(find.textContaining('CI o PIN incorrecto'), findsNothing);
    });

    testWidgets('lets the driver choose the tenant when the CI is in two', (
      tester,
    ) async {
      adapter.routes['POST /driver/auth/login'] = (body) =>
          body?['tenantSlug'] == 'central-b'
          ? success()
          : FakeReply.problem(
              409,
              'tenant-selection-required',
              extensions: {
                'tenants': [
                  {'slug': 'central-a', 'name': 'Central A'},
                  {'slug': 'central-b', 'name': 'Central B'},
                ],
              },
            );
      await pumpApp(tester);

      await enterCredentials(tester);
      await submit(tester);

      expect(find.byType(TenantScreen), findsOneWidget);
      expect(find.text('Central A'), findsOneWidget);
      expect(find.text('Central B'), findsOneWidget);

      await tester.tap(find.byKey(const ValueKey('tenant-central-b')));
      await tester.pumpAndSettle();

      expect(find.byType(StartShiftScreen), findsOneWidget);
      expect(adapter.calls.last.$2?['tenantSlug'], 'central-b');
      expect(adapter.calls.last.$2?['pin'], '111111');
      expect(container.read(pendingTenantSelectionProvider), isNull);
    });

    testWidgets('a failure while choosing the tenant returns to login', (
      tester,
    ) async {
      adapter.routes['POST /driver/auth/login'] = (body) =>
          body?['tenantSlug'] == null
          ? FakeReply.problem(
              409,
              'tenant-selection-required',
              extensions: {
                'tenants': [
                  {'slug': 'central-a', 'name': 'Central A'},
                ],
              },
            )
          : FakeReply.problem(403, 'driver-suspended');
      await pumpApp(tester);
      await enterCredentials(tester);
      await submit(tester);

      await tester.tap(find.byKey(const ValueKey('tenant-central-a')));
      await tester.pumpAndSettle();

      expect(find.byType(LoginScreen), findsOneWidget);
      expect(
        find.text('Tu cuenta está suspendida. Habla con la central.'),
        findsOneWidget,
      );
      expect(container.read(pendingTenantSelectionProvider), isNull);
    });

    testWidgets('going back from the tenant list forgets the PIN', (
      tester,
    ) async {
      loginReplies(
        FakeReply.problem(
          409,
          'tenant-selection-required',
          extensions: {
            'tenants': [
              {'slug': 'central-a', 'name': 'Central A'},
            ],
          },
        ),
      );
      await pumpApp(tester);
      await enterCredentials(tester);
      await submit(tester);

      await tester.tap(find.byTooltip('Volver'));
      await tester.pumpAndSettle();

      expect(find.byType(LoginScreen), findsOneWidget);
      expect(container.read(pendingTenantSelectionProvider), isNull);
      expect(find.bySemanticsLabel('PIN: 0 de 6 dígitos'), findsOneWidget);
    });

    testWidgets('remembers the drivers used on this phone', (tester) async {
      KeyValueStore(db).write(
        AuthRepository.recentDriversKey,
        jsonEncode([
          {'ci': '7000002', 'name': 'Roberto Choque Flores'},
        ]),
      );
      await pumpApp(tester);

      await tester.tap(find.text('Roberto Choque Flores'));
      await tester.pump();

      final field = tester.widget<TextField>(
        find.byKey(const ValueKey('login-ci')),
      );
      expect(field.controller?.text, '7000002');
    });

    testWidgets('a session ended by the server shows why on the login', (
      tester,
    ) async {
      await SessionStore(secure).write(sessionWith());
      await pumpApp(tester);

      container
          .read(authControllerProvider.notifier)
          .sessionEnded(SessionEndReason.deviceNotLinked);
      await tester.pumpAndSettle();

      expect(find.byType(LoginScreen), findsOneWidget);
      expect(
        find.text(SessionEndReason.deviceNotLinked.message),
        findsOneWidget,
      );
    });

    testWidgets('fits a small 360×640 screen with large text', (tester) async {
      tester.platformDispatcher.textScaleFactorTestValue = 1.3;
      addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

      await pumpApp(tester, size: const Size(360, 640));
      await enterCredentials(tester);

      expect(tester.takeException(), isNull);
    });
  });

  group('logout', () {
    testWidgets('closes the session and returns to the login', (tester) async {
      adapter.routes['POST /driver/auth/logout'] = (_) => const FakeReply(204);
      await SessionStore(secure).write(sessionWith());
      await pumpApp(tester);

      await tester.tap(find.byTooltip('Más opciones'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Cerrar sesión'));
      await tester.pumpAndSettle();
      await tester.tap(find.widgetWithText(FilledButton, 'Cerrar sesión'));
      await tester.pumpAndSettle();

      expect(find.byType(LoginScreen), findsOneWidget);
      expect(secure.values, isEmpty);
      expect(adapter.calls.single.$2, {'refreshToken': 'refresh-1'});
      expect(trackingStops, 1);
    });

    testWidgets('warns about the pending positions and deletes them after '
        'stopping the service', (tester) async {
      adapter.routes['POST /driver/auth/logout'] = (_) => const FakeReply(204);
      await SessionStore(secure).write(sessionWith());
      void fill(String driverId, int count) {
        final queue = SqlitePositionQueue(
          db,
          driverId: driverId,
          sessionId: 'session-$driverId',
        );
        for (var i = 0; i < count; i++) {
          queue.add(
            lat: -17.3935,
            lng: -66.157,
            accuracyM: 8,
            recordedAt: DateTime.utc(2026, 12, 3, 14, 5, i),
          );
        }
      }

      fill('driver-1', 3);
      fill('driver-2', 1);
      await pumpApp(tester);

      await tester.tap(find.byTooltip('Más opciones'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Cerrar sesión'));
      await tester.pumpAndSettle();

      expect(
        tester.widget<Text>(find.byKey(const ValueKey('logout-warning'))).data,
        contains(
          'Quedan 3 posiciones sin enviar en este celular y se '
          'borrarán.',
        ),
      );

      await tester.tap(find.byKey(const ValueKey('logout-confirm')));
      await tester.pumpAndSettle();

      expect(find.byType(LoginScreen), findsOneWidget);
      expect(pendingWhenTrackingStopped, 3);
      expect(SqlitePositionQueue.pendingFor(db, 'driver-1'), 0);
      expect(SqlitePositionQueue.pendingFor(db, 'driver-2'), 1);
    });

    testWidgets('without pending positions it does not mention them', (
      tester,
    ) async {
      await SessionStore(secure).write(sessionWith());
      await pumpApp(tester);

      await tester.tap(find.byTooltip('Más opciones'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Cerrar sesión'));
      await tester.pumpAndSettle();

      expect(
        tester.widget<Text>(find.byKey(const ValueKey('logout-warning'))).data,
        'Para volver a entrar necesitarás tu CI y tu PIN.',
      );
    });

    testWidgets('is enabled when the assignment could not be loaded', (
      tester,
    ) async {
      await SessionStore(secure).write(sessionWith());
      await pumpApp(tester, assignmentFails: true);

      await tester.tap(find.byTooltip('Más opciones'));
      await tester.pumpAndSettle();

      final item = tester.widget<PopupMenuItem<Object?>>(
        find.ancestor(
          of: find.text('Cerrar sesión'),
          matching: find.byWidgetPredicate((w) => w is PopupMenuItem),
        ),
      );
      expect(item.enabled, isTrue);
    });

    testWidgets('is not offered while a shift is active', (tester) async {
      await SessionStore(secure).write(sessionWith());
      await pumpApp(tester, activeShift: true);

      expect(find.byType(EnRouteScreen), findsOneWidget);
      expect(find.byTooltip('Más opciones'), findsNothing);
      expect(find.text('Cerrar sesión'), findsNothing);
    });
  });
}
