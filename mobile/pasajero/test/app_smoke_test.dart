import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_pasajero/main.dart' as app;

void main() {
  group('PasajeroApp', () {
    testWidgets('main() starts the app on the home screen', (tester) async {
      app.main();
      await tester.pump();

      expect(find.byType(app.PasajeroApp), findsOneWidget);
      expect(find.byType(app.HomeScreen), findsOneWidget);
    });

    testWidgets('uses "MiBus" as the app title', (tester) async {
      await tester.pumpWidget(const app.PasajeroApp());

      final materialApp = tester.widget<MaterialApp>(find.byType(MaterialApp));
      expect(materialApp.title, 'MiBus');
      expect(materialApp.debugShowCheckedModeBanner, isFalse);
    });

    testWidgets('shows "MiBus" in the app bar', (tester) async {
      await tester.pumpWidget(const app.PasajeroApp());

      expect(
        find.descendant(of: find.byType(AppBar), matching: find.text('MiBus')),
        findsOneWidget,
      );
    });

    testWidgets('shows a sample fare formatted by mibus_core', (tester) async {
      await tester.pumpWidget(const app.PasajeroApp());

      expect(find.text('Pasaje de ejemplo: Bs 3,00'), findsOneWidget);
    });
  });
}
