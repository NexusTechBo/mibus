import 'package:flutter/foundation.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../app/routes.dart';

class LinesScreen extends StatelessWidget {
  const LinesScreen({super.key, this.showDevTools = !kReleaseMode});

  final bool showDevTools;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Líneas')),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          Text(
            'Pronto verás aquí todas las líneas de tu ciudad.',
            style: textTheme.bodyLarge,
          ),
          if (showDevTools) ...[
            const SizedBox(height: 24),
            ListTile(
              key: const ValueKey('open-dev'),
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.developer_mode),
              title: const Text('Prueba de tiempo real'),
              subtitle: const Text('Herramienta de desarrollo'),
              onTap: () => context.push(AppRoutes.dev),
            ),
          ],
        ],
      ),
    );
  }
}
