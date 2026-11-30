import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

void main() {
  runApp(const ChoferApp());
}

/// Root widget of the MiBus Chofer app.
class ChoferApp extends StatelessWidget {
  const ChoferApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'MiBus Chofer',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        // Provisional brand color (docs/diseno/tokens.md) until the theme lands.
        colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF0E6B55)),
      ),
      home: const HomeScreen(),
    );
  }
}

/// Placeholder home screen for Hito 0.
///
/// Shows a sample fare to check that the workspace link to `mibus_core`
/// works.
class HomeScreen extends StatelessWidget {
  const HomeScreen({super.key});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('MiBus Chofer')),
      body: Center(child: Text('Pasaje de ejemplo: ${formatBs(300)}')),
    );
  }
}
