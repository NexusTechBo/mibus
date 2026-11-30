import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_chofer/main.dart' as app;

void main() {
  group('ChoferApp', () {
    testWidgets('main() starts the app on the home screen', (tester) async {
      app.main();
      await tester.pump();

      expect(find.byType(app.ChoferApp), findsOneWidget);
      expect(find.byType(app.HomeScreen), findsOneWidget);
    });

    testWidgets('uses "MiBus Chofer" as the app title', (tester) async {
      await tester.pumpWidget(const app.ChoferApp());

      final materialApp = tester.widget<MaterialApp>(find.byType(MaterialApp));
      expect(materialApp.title, 'MiBus Chofer');
      expect(materialApp.debugShowCheckedModeBanner, isFalse);
    });

    testWidgets('shows "MiBus Chofer" in the app bar', (tester) async {
      await tester.pumpWidget(const app.ChoferApp());

      expect(
        find.descendant(
          of: find.byType(AppBar),
          matching: find.text('MiBus Chofer'),
        ),
        findsOneWidget,
      );
    });

    testWidgets('shows a sample fare formatted by mibus_core', (tester) async {
      await tester.pumpWidget(const app.ChoferApp());

      expect(find.text('Pasaje de ejemplo: Bs 3,00'), findsOneWidget);
    });
  });
}
