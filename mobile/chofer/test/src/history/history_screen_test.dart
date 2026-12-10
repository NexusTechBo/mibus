import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/history/history_screen.dart';

import '../auth/fakes.dart';
import '../shift/shift_harness.dart';

void main() {
  late ShiftHarness harness;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
  });

  tearDown(() => harness.dispose());

  Future<void> openHistory(WidgetTester tester) async {
    await harness.pumpApp(tester);
    await tapKey(tester, 'open-history');
    expect(find.byType(HistoryScreen), findsOneWidget);
  }

  List<ShiftCall> historyCalls(String period) => [
    for (final call in harness.backend.callsTo(FakeShiftBackend.historyPath))
      if (call.query['period'] == period) call,
  ];

  testWidgets('asks today, the week and the first page of the month', (
    tester,
  ) async {
    await openHistory(tester);

    expect(historyCalls('Today').single.query, {
      'period': 'Today',
      'page': '1',
      'pageSize': '50',
    });
    expect(historyCalls('Week').single.query, {
      'period': 'Week',
      'page': '1',
      'pageSize': '1',
    });
    expect(historyCalls('Month').single.query, {
      'period': 'Month',
      'page': '1',
      'pageSize': '20',
    });
  });

  testWidgets('without shifts it says so', (tester) async {
    await openHistory(tester);

    expect(find.text('Mis turnos'), findsOneWidget);
    expect(
      textIn('today-subtitle', 'Hoy · todavía no tienes turnos'),
      findsOneWidget,
    );
    expect(textIn('today-trips', '0'), findsOneWidget);
    expect(textIn('today-trips', 'vueltas'), findsOneWidget);
    expect(textIn('today-duration', '0 min'), findsOneWidget);
    expect(textIn('today-distance', '—'), findsOneWidget);
    expect(textIn('week-summary', '0 vueltas · 0 min en ruta'), findsOneWidget);
    expect(textIn('week-shifts', '0 turnos'), findsOneWidget);
    expect(
      textIn('past-empty', 'Todavía no tienes turnos este mes.'),
      findsOneWidget,
    );
  });

  testWidgets('with shifts it shows totals and rows in La Paz time', (
    tester,
  ) async {
    harness.backend.history = (period, page, pageSize) => switch (period) {
      'Today' => historyJson(
        period: period,
        shifts: 2,
        trips: 5,
        minutes: 254,
        km: 38.6,
        items: [
          summaryJson(
            id: 'shift-2',
            internalNumber: '27',
            startedAt: DateTime.utc(2026, 12, 4, 16),
          ),
          summaryJson(
            id: 'shift-1',
            internalNumber: '12',
            startedAt: DateTime.utc(2026, 12, 4, 11, 46),
            endedAt: DateTime.utc(2026, 12, 4, 15, 10),
          ),
        ],
      ),
      'Week' => historyJson(
        period: period,
        shifts: 1,
        trips: 1,
        minutes: 1250,
        pageSize: 1,
      ),
      _ => historyJson(
        period: period,
        items: [
          summaryJson(
            id: 'shift-a',
            internalNumber: '27',
            startedAt: DateTime.utc(2026, 12, 4, 2, 30),
            endedAt: DateTime.utc(2026, 12, 4, 10, 5),
            trips: 1,
          ),
          summaryJson(
            id: 'shift-b',
            internalNumber: '12',
            startedAt: DateTime.utc(2026, 12, 4, 16),
          ),
        ],
      ),
    };

    await openHistory(tester);

    expect(
      textIn('today-subtitle', 'Hoy · Int. 27 · desde 07:46'),
      findsOneWidget,
    );
    expect(textIn('today-trips', '5'), findsOneWidget);
    expect(textIn('today-trips', 'vueltas'), findsOneWidget);
    expect(textIn('today-duration', '4 h 14'), findsOneWidget);
    expect(textIn('today-distance', '39 km'), findsOneWidget);
    expect(
      find.text('Los km se calculan al terminar cada vuelta.'),
      findsOneWidget,
    );
    expect(
      textIn('week-summary', '1 vuelta · 20 h 50 en ruta'),
      findsOneWidget,
    );
    expect(textIn('week-shifts', '1 turno'), findsOneWidget);

    expect(textIn('past-shift-shift-a', 'Jueves 3'), findsOneWidget);
    expect(
      textIn('past-shift-shift-a', 'Int. 27 · 22:30 – 06:05'),
      findsOneWidget,
    );
    expect(textIn('past-shift-shift-a', '1 vuelta'), findsOneWidget);
    expect(textIn('past-shift-shift-b', 'Viernes 4'), findsOneWidget);
    expect(
      textIn('past-shift-shift-b', 'Int. 12 · 12:00 – en curso'),
      findsOneWidget,
    );
    expect(textIn('past-shift-shift-b', '6 vueltas'), findsOneWidget);
    expect(byKey('past-empty'), findsNothing);
  });

  testWidgets('loads the next page of the month when scrolling', (
    tester,
  ) async {
    final all = [
      for (var i = 1; i <= 25; i++)
        summaryJson(
          id: 'shift-$i',
          startedAt: DateTime.utc(2026, 12, 4, 12).subtract(Duration(days: i)),
          endedAt: DateTime.utc(2026, 12, 4, 20).subtract(Duration(days: i)),
        ),
    ];
    harness.backend.history = (period, page, pageSize) => period == 'Month'
        ? historyJson(
            period: period,
            items: all.skip((page - 1) * pageSize).take(pageSize).toList(),
            total: all.length,
            page: page,
            pageSize: pageSize,
          )
        : historyJson(period: period);

    await openHistory(tester);

    expect(byKey('past-shift-shift-1'), findsOneWidget);
    expect(byKey('past-shift-shift-21'), findsNothing);

    await tester.scrollUntilVisible(byKey('past-shift-shift-25'), 400);
    await tester.pumpAndSettle();

    expect(historyCalls('Month').map((call) => call.query['page']), ['1', '2']);
    expect(byKey('past-shift-shift-25'), findsOneWidget);

    await tester.drag(find.byType(Scrollable), const Offset(0, -3000));
    await tester.pumpAndSettle();

    expect(historyCalls('Month'), hasLength(2));
  });

  testWidgets('a failed next page waits for Reintentar instead of retrying', (
    tester,
  ) async {
    final all = [
      for (var i = 1; i <= 25; i++)
        summaryJson(
          id: 'shift-$i',
          startedAt: DateTime.utc(2026, 12, 4, 12).subtract(Duration(days: i)),
          endedAt: DateTime.utc(2026, 12, 4, 20).subtract(Duration(days: i)),
        ),
    ];
    var failSecondPage = true;
    harness.backend.history = (period, page, pageSize) => period == 'Month'
        ? historyJson(
            period: period,
            items: all.skip((page - 1) * pageSize).take(pageSize).toList(),
            total: all.length,
            page: page,
            pageSize: pageSize,
          )
        : historyJson(period: period);
    harness.backend.overrides[FakeShiftBackend.historyPath] = (call) {
      final period = call.query['period'] as String? ?? 'Today';
      final page = int.parse(call.query['page'] as String? ?? '1');
      final pageSize = int.parse(call.query['pageSize'] as String? ?? '20');
      if (failSecondPage && period == 'Month' && page == 2) {
        return FakeReply.problem(503, 'unavailable');
      }
      return FakeReply(200, harness.backend.history(period, page, pageSize));
    };

    await openHistory(tester);
    await tester.scrollUntilVisible(byKey('past-retry'), 400);
    await tester.pumpAndSettle();
    await tester.drag(find.byType(Scrollable), const Offset(0, -600));
    await tester.pumpAndSettle();
    await tester.drag(find.byType(Scrollable), const Offset(0, 300));
    await tester.pumpAndSettle();
    await tester.drag(find.byType(Scrollable), const Offset(0, -600));
    await tester.pumpAndSettle();

    expect(historyCalls('Month').map((call) => call.query['page']), ['1', '2']);

    failSecondPage = false;
    await tapKey(tester, 'past-retry');

    expect(historyCalls('Month').map((call) => call.query['page']), [
      '1',
      '2',
      '2',
    ]);
    await tester.scrollUntilVisible(byKey('past-shift-shift-25'), 400);
    expect(byKey('past-shift-shift-25'), findsOneWidget);
  });

  testWidgets('a failed month page offers Reintentar', (tester) async {
    harness.backend.offline.add(FakeShiftBackend.historyPath);
    await openHistory(tester);

    expect(
      find.text(
        'No se pudo cargar el resumen de hoy. Desliza hacia abajo '
        'para reintentar.',
      ),
      findsOneWidget,
    );
    expect(textIn('week-summary', 'No se pudo cargar'), findsOneWidget);

    harness.backend.offline.clear();
    await tapKey(tester, 'past-retry');

    expect(
      textIn('past-empty', 'Todavía no tienes turnos este mes.'),
      findsOneWidget,
    );
  });
}
