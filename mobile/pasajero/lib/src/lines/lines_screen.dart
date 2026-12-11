import 'package:material_ui/material_ui.dart';

class LinesScreen extends StatelessWidget {
  const LinesScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Líneas')),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Text(
            'Pronto verás aquí todas las líneas de tu ciudad. Mientras tanto, '
            'búscalas con «¿A dónde vas?» en el mapa.',
            style: textTheme.bodyLarge,
          ),
        ],
      ),
    );
  }
}
