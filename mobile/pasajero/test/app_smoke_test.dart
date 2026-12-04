import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/main.dart' as app;
import 'package:mibus_pasajero/src/poc/pasajero_poc_controller.dart';
import 'package:mibus_pasajero/src/poc/poc_screen.dart';

void main() {
  group('PasajeroApp', () {
    late PasajeroPocController controller;

    setUp(() {
      controller = PasajeroPocController(feed: _OfflineFeed());
    });

    testWidgets('starts on the proof of concept screen', (tester) async {
      await tester.pumpWidget(app.PasajeroApp(controller: controller));

      expect(find.byType(PocScreen), findsOneWidget);
    });

    testWidgets('uses "MiBus" as the app title', (tester) async {
      await tester.pumpWidget(app.PasajeroApp(controller: controller));

      final materialApp = tester.widget<MaterialApp>(find.byType(MaterialApp));
      expect(materialApp.title, 'MiBus');
      expect(materialApp.debugShowCheckedModeBanner, isFalse);
    });

    testWidgets('shows the app name in the app bar', (tester) async {
      await tester.pumpWidget(app.PasajeroApp(controller: controller));

      expect(
        find.descendant(
          of: find.byType(AppBar),
          matching: find.text('MiBus · PoC'),
        ),
        findsOneWidget,
      );
    });

    testWidgets('offers both directions of line 105', (tester) async {
      await tester.pumpWidget(app.PasajeroApp(controller: controller));

      expect(find.text('Línea 105 · Ida'), findsOneWidget);
      expect(find.text('Línea 105 · Vuelta'), findsOneWidget);
      expect(find.text('Sin buses en este sentido'), findsOneWidget);
    });
  });
}

final class _OfflineFeed implements LiveFeed {
  final _busMoved = StreamController<BusMoved>.broadcast();
  final _busRemoved = StreamController<BusRemoved>.broadcast();
  final _snapshots = StreamController<LineSnapshot>.broadcast();
  final _status = StreamController<LiveFeedStatus>.broadcast();

  @override
  Stream<BusMoved> get busMoved => _busMoved.stream;

  @override
  Stream<BusRemoved> get busRemoved => _busRemoved.stream;

  @override
  Stream<LineSnapshot> get snapshots => _snapshots.stream;

  @override
  Stream<LiveFeedStatus> get statusChanges => _status.stream;

  final connectionFailureController =
      StreamController<ConnectionFailure>.broadcast();

  @override
  Stream<ConnectionFailure> get connectionFailures =>
      connectionFailureController.stream;

  @override
  LiveFeedStatus get status => LiveFeedStatus.disconnected;

  @override
  int get reconnectCount => 0;

  @override
  Object? get lastError => null;

  @override
  Future<void> connect() async {}

  @override
  Future<void> reconnectNow() async {}

  @override
  Future<void> disconnect() async {}

  @override
  Future<void> joinLine(String lineId, Direction direction) async {}

  @override
  Future<void> leaveLine(String lineId, Direction direction) async {}

  @override
  Future<void> dispose() async {
    await _busMoved.close();
    await _busRemoved.close();
    await _snapshots.close();
    await _status.close();
  }
}
