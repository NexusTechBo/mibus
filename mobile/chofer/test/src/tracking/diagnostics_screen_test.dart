import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/src/app/routes.dart';
import 'package:mibus_chofer/src/shift/start_timings.dart';
import 'package:mibus_chofer/src/tracking/diagnostics_screen.dart';

import '../shift/shift_harness.dart';

void main() {
  late ShiftHarness harness;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
  });

  tearDown(() => harness.dispose());

  test('formatElapsed shows ms below one second and seconds after', () {
    expect(formatElapsed(const Duration(milliseconds: 12)), '12 ms');
    expect(formatElapsed(const Duration(milliseconds: 999)), '999 ms');
    expect(formatElapsed(const Duration(milliseconds: 2100)), '2,1 s');
  });

  testWidgets('without a start there is no timings section', (tester) async {
    final container = await harness.pumpApp(tester);
    await harness.open(tester, container, AppRoutes.diagnostics);

    expect(find.byType(DiagnosticsScreen), findsOneWidget);
    expect(byKey('start-timings'), findsNothing);
    expect(find.text('Último inicio de turno'), findsNothing);
  });

  testWidgets('shows every step of the last start', (tester) async {
    final container = await harness.pumpApp(tester);
    container.read(startTimingsProvider.notifier)
      ..begin()
      ..permissions(const Duration(milliseconds: 12))
      ..openShift(const Duration(milliseconds: 180))
      ..reachedEnRoute(const Duration(milliseconds: 210))
      ..serviceStarted(const Duration(milliseconds: 900))
      ..firstStatus(const Duration(milliseconds: 2100));

    await harness.open(tester, container, AppRoutes.diagnostics);
    await tester.scrollUntilVisible(
      byKey('start-timings'),
      300,
      scrollable: find
          .descendant(
            of: find.byType(DiagnosticsScreen),
            matching: find.byType(Scrollable),
          )
          .first,
    );

    expect(textIn('start-timings', 'Último inicio de turno'), findsOneWidget);
    expect(textIn('start-timings', '12 ms'), findsOneWidget);
    expect(
      textIn('start-timings', 'Abrir turno en el servidor'),
      findsOneWidget,
    );
    expect(textIn('start-timings', '180 ms'), findsOneWidget);
    expect(textIn('start-timings', '210 ms'), findsOneWidget);
    expect(textIn('start-timings', '900 ms'), findsOneWidget);
    expect(
      textIn('start-timings', 'Primera señal del servicio'),
      findsOneWidget,
    );
    expect(textIn('start-timings', '2,1 s'), findsOneWidget);
  });

  testWidgets('a step still running shows a dash', (tester) async {
    final container = await harness.pumpApp(tester);
    container.read(startTimingsProvider.notifier)
      ..begin()
      ..permissions(const Duration(milliseconds: 340))
      ..openShift(const Duration(milliseconds: 180))
      ..reachedEnRoute(const Duration(milliseconds: 530));

    await harness.open(tester, container, AppRoutes.diagnostics);
    await tester.scrollUntilVisible(
      byKey('start-timings'),
      300,
      scrollable: find
          .descendant(
            of: find.byType(DiagnosticsScreen),
            matching: find.byType(Scrollable),
          )
          .first,
    );

    expect(textIn('start-timings', '340 ms'), findsOneWidget);
    expect(textIn('start-timings', '—'), findsNWidgets(2));
  });
}
