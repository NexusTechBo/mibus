import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/main.dart' as app;
import 'package:mibus_chofer/src/permissions/permission_flow.dart';
import 'package:mibus_chofer/src/permissions/permission_gateway.dart';
import 'package:mibus_chofer/src/poc/chofer_poc_controller.dart';
import 'package:mibus_chofer/src/poc/poc_screen.dart';
import 'package:mibus_chofer/src/tracking/tracking_service.dart';
import 'package:mibus_chofer/src/tracking/tracking_stats.dart';

void main() {
  group('ChoferApp', () {
    late ChoferPocController controller;

    setUp(() {
      controller = ChoferPocController(
        service: _IdleTrackingService(),
        permissions: PermissionFlow(_GrantedPermissions()),
      );
    });

    testWidgets('starts on the proof of concept screen', (tester) async {
      await tester.pumpWidget(app.ChoferApp(controller: controller));

      expect(find.byType(PocScreen), findsOneWidget);
    });

    testWidgets('uses "MiBus Chofer" as the app title', (tester) async {
      await tester.pumpWidget(app.ChoferApp(controller: controller));

      final materialApp = tester.widget<MaterialApp>(find.byType(MaterialApp));
      expect(materialApp.title, 'MiBus Chofer');
      expect(materialApp.debugShowCheckedModeBanner, isFalse);
    });

    testWidgets('shows the app name in the app bar', (tester) async {
      await tester.pumpWidget(app.ChoferApp(controller: controller));

      expect(
        find.descendant(
          of: find.byType(AppBar),
          matching: find.text('MiBus Chofer · PoC'),
        ),
        findsOneWidget,
      );
    });

    testWidgets('offers to start sending when the service is stopped', (
      tester,
    ) async {
      await tester.pumpWidget(app.ChoferApp(controller: controller));
      await tester.pump();

      expect(find.text('Iniciar envío'), findsOneWidget);
      expect(find.text('poc-bus-1'), findsOneWidget);
    });
  });
}

final class _IdleTrackingService implements TrackingService {
  final _stats = StreamController<TrackingStats>.broadcast();

  @override
  Stream<TrackingStats> get stats => _stats.stream;

  @override
  Future<bool> isRunning() async => false;

  @override
  Future<void> start() async {}

  @override
  Future<void> stop() async {}

  @override
  void requestStats() {}

  @override
  void dispose() => unawaited(_stats.close());
}

final class _GrantedPermissions implements PermissionGateway {
  @override
  Future<LocationAccess> locationAccess() async => LocationAccess.whileInUse;

  @override
  Future<LocationAccess> requestLocation() async => LocationAccess.whileInUse;

  @override
  Future<bool> isLocationServiceEnabled() async => true;

  @override
  Future<bool> notificationsGranted() async => true;

  @override
  Future<bool> requestNotifications() async => true;

  @override
  Future<bool> isIgnoringBatteryOptimizations() async => true;

  @override
  Future<bool> requestIgnoreBatteryOptimizations() async => true;

  @override
  Future<void> openAppSettings() async {}
}
