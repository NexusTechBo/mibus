import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/shift/choose_bus_screen.dart';
import 'package:mibus_chofer/src/shift/start_shift_screen.dart';

import '../auth/fakes.dart';
import 'shift_harness.dart';

void main() {
  late ShiftHarness harness;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
  });

  tearDown(() => harness.dispose());

  List<Map<String, Object?>> manyBuses(int count) => [
    for (var i = 1; i <= count; i++)
      busJson(
        id: 'bus-$i',
        internalNumber: '$i'.padLeft(2, '0'),
        plate: '${1000 + i}XYZ',
        inShift: i == 3,
      ),
  ];

  List<ShiftCall> busCalls() =>
      harness.backend.callsTo(FakeShiftBackend.busesPath);

  Future<void> openChooser(WidgetTester tester) async {
    await harness.pumpApp(tester);
    await tapKey(tester, 'change-bus');
    expect(find.byType(ChooseBusScreen), findsOneWidget);
  }

  testWidgets('lists the buses with the In shift badge', (tester) async {
    await openChooser(tester);

    expect(find.text('Elegir bus'), findsOneWidget);
    expect(textIn('bus-option-bus-2', 'Interno 12'), findsOneWidget);
    expect(
      textIn('bus-option-bus-2', 'Placa 9001XYZ · Línea 105'),
      findsOneWidget,
    );
    expect(textIn('bus-option-bus-2', 'En turno'), findsNothing);
    expect(textIn('bus-option-bus-3', 'Interno 31'), findsOneWidget);
    expect(textIn('bus-option-bus-3', 'En turno'), findsOneWidget);
    expect(busCalls().single.query, {'page': '1', 'pageSize': '30'});
    expect(
      tester.getSize(byKey('bus-option-bus-2')).height,
      greaterThanOrEqualTo(72),
    );
  });

  testWidgets('choosing a bus brings it back and starts with it', (
    tester,
  ) async {
    await openChooser(tester);

    await tapKey(tester, 'bus-option-bus-3');

    expect(find.byType(StartShiftScreen), findsOneWidget);
    expect(find.text('Bus elegido'), findsOneWidget);
    expect(find.text('Interno 31'), findsOneWidget);
    expect(find.text('En turno'), findsOneWidget);

    await tapKey(tester, 'start-shift');

    expect(
      harness.backend.callsTo(FakeShiftBackend.startPath).single.body?['busId'],
      'bus-3',
    );
  });

  testWidgets('waits for the debounce and searches only the last text', (
    tester,
  ) async {
    await openChooser(tester);
    expect(busCalls(), hasLength(1));

    await tester.enterText(byKey('bus-search'), '3');
    await tester.pump(const Duration(milliseconds: 200));
    await tester.enterText(byKey('bus-search'), '31');
    await tester.pump(const Duration(milliseconds: 399));

    expect(busCalls(), hasLength(1));

    await tester.pump(const Duration(milliseconds: 1));
    await tester.pumpAndSettle();

    expect(busCalls(), hasLength(2));
    expect(busCalls().last.query, {'q': '31', 'page': '1', 'pageSize': '30'});
    expect(byKey('bus-option-bus-3'), findsOneWidget);
    expect(byKey('bus-option-bus-2'), findsNothing);
  });

  testWidgets('a search without results says so', (tester) async {
    await openChooser(tester);

    await tester.enterText(byKey('bus-search'), 'zz');
    await tester.pump(const Duration(milliseconds: 400));
    await tester.pumpAndSettle();

    expect(find.text('No hay buses con «zz».'), findsOneWidget);
  });

  testWidgets('loads the next page when scrolling to the end', (tester) async {
    harness.backend.buses = manyBuses(45);
    await openChooser(tester);

    expect(busCalls().single.query['page'], '1');
    expect(textIn('bus-option-bus-3', 'En turno'), findsOneWidget);
    expect(byKey('bus-option-bus-31'), findsNothing);

    await tester.scrollUntilVisible(
      byKey('bus-option-bus-45'),
      400,
      scrollable: find.byType(Scrollable).last,
    );
    await tester.pumpAndSettle();

    expect(busCalls().map((call) => call.query['page']), ['1', '2']);
    expect(byKey('bus-option-bus-45'), findsOneWidget);

    await tester.drag(find.byType(Scrollable).last, const Offset(0, -2000));
    await tester.pumpAndSettle();

    expect(busCalls(), hasLength(2));
  });

  testWidgets('a failed next page waits for Reintentar instead of retrying', (
    tester,
  ) async {
    harness.backend.buses = manyBuses(45);
    var failSecondPage = true;
    harness.backend.overrides[FakeShiftBackend.busesPath] = (call) {
      if (failSecondPage && call.query['page'] == '2') {
        return FakeReply.problem(503, 'unavailable');
      }
      final page = int.parse(call.query['page'] as String? ?? '1');
      return FakeReply(200, {
        'items': harness.backend.buses.skip((page - 1) * 30).take(30).toList(),
        'total': harness.backend.buses.length,
        'page': page,
        'pageSize': 30,
      });
    };
    await openChooser(tester);
    final list = find.byType(Scrollable).last;

    await tester.scrollUntilVisible(
      byKey('bus-search-retry'),
      400,
      scrollable: list,
    );
    await tester.pumpAndSettle();
    await tester.drag(list, const Offset(0, -600));
    await tester.pumpAndSettle();
    await tester.drag(list, const Offset(0, 300));
    await tester.pumpAndSettle();
    await tester.drag(list, const Offset(0, -600));
    await tester.pumpAndSettle();

    expect(busCalls().map((call) => call.query['page']), ['1', '2']);

    failSecondPage = false;
    await tapKey(tester, 'bus-search-retry');

    expect(busCalls().map((call) => call.query['page']), ['1', '2', '2']);
    await tester.scrollUntilVisible(
      byKey('bus-option-bus-45'),
      400,
      scrollable: list,
    );
    expect(byKey('bus-option-bus-45'), findsOneWidget);
  });

  testWidgets('a failed page offers Reintentar', (tester) async {
    harness.backend.offline.add(FakeShiftBackend.busesPath);
    await openChooser(tester);

    expect(
      find.text('Sin conexión con MiBus. Revisa tu señal e intenta de nuevo.'),
      findsOneWidget,
    );

    harness.backend.offline.clear();
    await tapKey(tester, 'bus-search-retry');

    expect(byKey('bus-option-bus-2'), findsOneWidget);
  });
}
