import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'src/poc/pasajero_poc_controller.dart';
import 'src/poc/poc_screen.dart';

void main() {
  runApp(
    PasajeroApp(
      controller: PasajeroPocController(
        feed: SignalRLiveFeed.forBackend(mibusApiBaseUri),
      ),
    ),
  );
}

/// Root widget of the MiBus app.
class PasajeroApp extends StatelessWidget {
  /// Creates the app with the proof of concept [controller].
  const PasajeroApp({super.key, required this.controller});

  /// The state of the proof of concept screen.
  final PasajeroPocController controller;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'MiBus',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        // Provisional brand color (docs/diseno/tokens.md) until the theme lands.
        colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF0E6B55)),
      ),
      home: PocScreen(controller: controller),
    );
  }
}
