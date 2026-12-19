import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/api/public_api.dart';
import 'package:mibus_pasajero/src/app/routes.dart';
import 'package:mibus_pasajero/src/app/router.dart';

import '../fakes.dart';

Future<void> _openDetail(WidgetTester tester, AppHarness harness) async {
  await harness.pumpApp(tester);
  harness.location.emit(heroinas);
  await tester.pumpAndSettle();
  harness.container
      .read(routerProvider)
      .push(AppRoutes.lineDetail(line105, Direction.outbound));
  await tester.pumpAndSettle();
}

LineBusMoved _moved({required int progressM, required int second}) =>
    LineBusMoved(
      busId: bus27,
      lat: -17.391,
      lng: -66.151,
      recordedAt: DateTime.utc(2026, 12, 10, 14, 0, second),
      speedKmh: 18,
      progressM: progressM,
      routeId: routeOut,
    );

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('shows the next buses towards the passenger and the route', (
    tester,
  ) async {
    await _openDetail(tester, harness);

    expect(harness.feed.joined, [(line105, Direction.outbound)]);
    harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
    await tester.pump();

    expect(find.text('Línea 105'), findsOneWidget);
    expect(find.text('Próximos hacia ti'), findsOneWidget);
    expect(find.byKey(const ValueKey('arrival-$bus27')), findsOneWidget);
    expect(find.text('Interno 27'), findsOneWidget);
    expect(find.text('Recorrido'), findsOneWidget);

    final notify = tester.widget<ButtonStyleButton>(
      find.byKey(const ValueKey('notify-me')),
    );
    expect(notify.onPressed, isNotNull);
    await harness.unmount(tester);
  });

  testWidgets('updates the arrival with the live position of the bus', (
    tester,
  ) async {
    await _openDetail(tester, harness);
    harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
    await tester.pump();

    final arrival = find.byKey(const ValueKey('arrival-$bus27'));
    expect(
      find.descendant(of: arrival, matching: find.text('2')),
      findsOneWidget,
    );

    harness.feed.lineMoved(
      line105,
      Direction.outbound,
      _moved(progressM: 2900, second: 20),
    );
    await tester.pump();

    expect(
      find.descendant(of: arrival, matching: find.text('<1')),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });

  testWidgets('shows a bus that is here and then passing', (tester) async {
    await _openDetail(tester, harness);
    harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
    await tester.pump();
    final arrival = find.byKey(const ValueKey('arrival-$bus27'));

    harness.feed.lineMoved(
      line105,
      Direction.outbound,
      _moved(progressM: 3010, second: 20),
    );
    await tester.pump();
    expect(
      find.descendant(of: arrival, matching: find.text('Aquí')),
      findsOneWidget,
    );
    expect(
      find.descendant(of: arrival, matching: find.textContaining('Está aquí')),
      findsOneWidget,
    );

    harness.feed.lineMoved(
      line105,
      Direction.outbound,
      _moved(progressM: 3060, second: 30),
    );
    await tester.pump();
    expect(
      find.descendant(
        of: arrival,
        matching: find.textContaining('Pasando · hace 60 m'),
      ),
      findsOneWidget,
    );

    harness.feed.lineMoved(
      line105,
      Direction.outbound,
      _moved(progressM: 3150, second: 40),
    );
    await tester.pump();
    expect(arrival, findsNothing);
    await harness.unmount(tester);
  });

  testWidgets('warns while reconnecting and leaves the line on exit', (
    tester,
  ) async {
    await _openDetail(tester, harness);

    harness.feed.setStatus(LiveFeedStatus.reconnecting);
    await tester.pump();
    expect(find.text('Reconectando…'), findsOneWidget);

    harness.feed.setStatus(LiveFeedStatus.connected);
    await tester.pump();
    expect(find.text('Reconectando…'), findsNothing);

    await tester.tap(find.byTooltip('Volver'));
    await tester.pumpAndSettle();
    expect(harness.feed.joined, isEmpty);
    await harness.unmount(tester);
  });

  testWidgets('explains when the arrival times are unavailable', (
    tester,
  ) async {
    harness.repository.etaError = const ApiProblem(status: 503);
    await _openDetail(tester, harness);

    expect(
      find.text('Los tiempos de llegada no están disponibles por ahora.'),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });

  testWidgets('warns when the passenger is far from the route', (tester) async {
    harness.repository.eta = etaFixture(farFromRoute: true);
    await _openDetail(tester, harness);

    expect(
      find.text('Estás a 800 m de esta ruta: los tiempos son aproximados.'),
      findsOneWidget,
    );
    await harness.unmount(tester);
  });

  testWidgets('shows a failed JoinLine until the snapshot arrives', (
    tester,
  ) async {
    await _openDetail(tester, harness);

    harness.feed.failJoin(line105, Direction.outbound);
    await tester.pump();
    expect(find.byKey(const ValueKey('join-failed')), findsOneWidget);

    harness.feed.snapshot(line105, Direction.outbound, [busMovedFixture()]);
    await tester.pump();
    expect(find.byKey(const ValueKey('join-failed')), findsNothing);
    await harness.unmount(tester);
  });

  testWidgets('reloads an offline detail when the connection returns', (
    tester,
  ) async {
    harness.feed.connectOnRequest = false;
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();
    await harness.container
        .read(lineDetailCacheProvider)
        .put(line105, etag: '"v1"', body: lineDetailFixture().toJson());
    harness.repository.detailError = const ApiProblem();
    harness.container
        .read(routerProvider)
        .push(AppRoutes.lineDetail(line105, Direction.outbound));
    await tester.pumpAndSettle();
    expect(find.byKey(const ValueKey('detail-offline')), findsOneWidget);

    harness.repository.detailError = null;
    harness.feed.setStatus(LiveFeedStatus.connected);
    await tester.pumpAndSettle();

    expect(harness.repository.count('detail:'), 2);
    expect(find.byKey(const ValueKey('detail-offline')), findsNothing);
    await harness.unmount(tester);
  });
}
