import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import '../fakes.dart';

void main() {
  late AppHarness harness;

  setUp(() => harness = AppHarness());

  testWidgets('header buttons end where the location button ends', (
    tester,
  ) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    final about = tester.getRect(find.byKey(const ValueKey('about-button')));
    final myLocation = tester.getRect(
      find.byKey(const ValueKey('my-location')),
    );
    expect(about.right, moreOrLessEquals(myLocation.right, epsilon: 0.5));
    final bell = tester.getRect(find.byKey(const ValueKey('alerts-button')));
    expect(about.left - bell.right, moreOrLessEquals(8, epsilon: 0.5));
    await harness.unmount(tester);
  });

  testWidgets('attribution sits on top of the nearby sheet and follows it', (
    tester,
  ) async {
    await harness.pumpApp(tester);
    harness.location.emit(heroinas);
    await tester.pumpAndSettle();

    Rect attribution() =>
        tester.getRect(find.byKey(const ValueKey('map-attribution')));
    double sheetTop() => tester
        .getTopLeft(
          find
              .descendant(
                of: find.byKey(const ValueKey('nearby-sheet')),
                matching: find.byType(Material),
              )
              .first,
        )
        .dy;

    expect(attribution().bottom, moreOrLessEquals(sheetTop() - 6, epsilon: 1));
    expect(attribution().left, 8);

    final before = attribution().bottom;
    await tester.dragFrom(Offset(400, sheetTop() + 12), const Offset(0, 150));
    await tester.pumpAndSettle();

    expect(attribution().bottom, greaterThan(before + 100));
    expect(attribution().bottom, moreOrLessEquals(sheetTop() - 6, epsilon: 1));
    await harness.unmount(tester);
  });
}
