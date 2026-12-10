import 'package:material_ui/material_ui.dart';

class FaresScreen extends StatelessWidget {
  const FaresScreen({super.key});

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Tarifas')),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Text(
            'Elige una línea para ver sus tarifas.',
            style: textTheme.bodyLarge,
          ),
          const SizedBox(height: 8),
          Text(
            'El pasaje se paga al chofer al subir.',
            style: textTheme.bodySmall,
          ),
        ],
      ),
    );
  }
}
