import 'package:flutter/rendering.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/app/router.dart';
import 'package:mibus_pasajero/src/app/routes.dart';

import '../fakes.dart';

SemanticsData _data(WidgetTester tester, Pattern label) =>
    tester.getSemantics(find.bySemanticsLabel(label).first).getSemanticsData();

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('Home rows, chips and attribution keep their actions', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    final row = _data(tester, RegExp(r'^Línea 105, '));
    expect(row.hasAction(SemanticsAction.tap), isTrue);
    expect(row.flagsCollection.isButton, isTrue);

    final home = _data(tester, 'Casa');
    expect(home.hasAction(SemanticsAction.tap), isTrue);
    expect(home.hasAction(SemanticsAction.longPress), isTrue);

    final attribution = _data(tester, RegExp(r'^Atribución del mapa'));
    expect(attribution.hasAction(SemanticsAction.tap), isTrue);

    await harness.unmount(tester);
    semantics.dispose();
  });

  testWidgets('line rows in Líneas keep the tap action', (tester) async {
    final semantics = tester.ensureSemantics();
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();
    harness.container.read(routerProvider).go(AppRoutes.lines);
    await tester.pumpAndSettle();

    final row = _data(tester, RegExp(r'^Línea 105, '));
    expect(row.hasAction(SemanticsAction.tap), isTrue);

    await harness.unmount(tester);
    semantics.dispose();
  });
}
