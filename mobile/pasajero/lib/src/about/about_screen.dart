import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:package_info_plus/package_info_plus.dart';
import 'package:url_launcher/url_launcher.dart';

import '../map/map_config.dart';

const String privacyText =
    'Tu ubicación no se guarda ni se envía a MiBus salvo para buscar líneas '
    'cercanas y calcular cuánto tarda el bus (redondeada).';

const String localDataText =
    'MiBus no pide cuenta: tus líneas favoritas, Casa, Trabajo y el aviso de '
    'llegada se guardan solo en este celular.';

typedef UrlOpener = Future<bool> Function(Uri uri);

final urlOpenerProvider = Provider<UrlOpener>(
  (ref) =>
      (uri) => launchUrl(uri, mode: LaunchMode.externalApplication),
);

final appVersionProvider = FutureProvider<String>((ref) async {
  final info = await PackageInfo.fromPlatform();
  return info.buildNumber.isEmpty
      ? info.version
      : '${info.version} (${info.buildNumber})';
});

final class AttributionLink {
  const AttributionLink(this.label, this.url);

  final String label;

  final String url;
}

List<AttributionLink> attributionLinksFor(String styleUrl) => [
  if (mapAttributionFor(styleUrl) != openStreetMapAttribution) ...const [
    AttributionLink('OpenFreeMap', 'https://openfreemap.org/'),
    AttributionLink('© OpenMapTiles', 'https://www.openmaptiles.org/'),
  ],
  const AttributionLink(
    '© Colaboradores de OpenStreetMap',
    'https://www.openstreetmap.org/copyright',
  ),
];

class AboutScreen extends ConsumerWidget {
  const AboutScreen({super.key, this.styleUrl = mapStyleUrl});

  final String styleUrl;

  Future<void> _open(BuildContext context, WidgetRef ref, String url) async {
    final messenger = ScaffoldMessenger.of(context);
    var opened = false;
    try {
      opened = await ref.read(urlOpenerProvider)(Uri.parse(url));
    } on Exception {
      opened = false;
    }
    if (!opened) {
      messenger.showSnackBar(SnackBar(content: Text('No se pudo abrir $url')));
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final version = ref.watch(appVersionProvider).value;
    final textTheme = Theme.of(context).textTheme;
    return Scaffold(
      appBar: AppBar(title: const Text('Acerca de MiBus')),
      body: ListView(
        key: const ValueKey('about-list'),
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 32),
        children: [
          Text(
            'MiBus',
            style: TextStyle(
              fontFamily: MiBusTypography.titleFontFamily,
              fontWeight: FontWeight.w700,
              fontSize: 24,
            ),
          ),
          Text(
            version == null ? 'Versión —' : 'Versión $version',
            key: const ValueKey('app-version'),
            style: textTheme.bodyMedium?.copyWith(color: MiBusColors.muted),
          ),
          const SizedBox(height: 8),
          Text(
            'Buses de Cochabamba en tiempo real: dónde están, cuánto tardan, '
            'qué tan llenos van y cuánto cuesta el pasaje.',
            style: textTheme.bodyMedium,
          ),
          const _Section('Privacidad'),
          Text(privacyText, style: textTheme.bodyMedium),
          const SizedBox(height: 8),
          Text(localDataText, style: textTheme.bodyMedium),
          const _Section('Mapa'),
          Text(
            'Datos del mapa de OpenStreetMap, con teselas de OpenFreeMap. '
            'Toca un enlace para ver su licencia.',
            style: textTheme.bodyMedium,
          ),
          const SizedBox(height: 4),
          for (final link in attributionLinksFor(styleUrl))
            ListTile(
              key: ValueKey('attribution-${link.url}'),
              contentPadding: EdgeInsets.zero,
              leading: const Icon(
                Icons.open_in_new,
                color: MiBusColors.primary,
              ),
              title: Text(
                link.label,
                style: const TextStyle(
                  color: MiBusColors.primary,
                  fontWeight: FontWeight.w600,
                ),
              ),
              onTap: () => unawaited(_open(context, ref, link.url)),
            ),
          const _Section('Software'),
          ListTile(
            key: const ValueKey('open-licenses'),
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.description_outlined),
            title: const Text('Licencias de software'),
            subtitle: const Text(
              'Incluye las tipografías Inter y Space Grotesk',
            ),
            onTap: () => showLicensePage(
              context: context,
              applicationName: 'MiBus',
              applicationVersion: version,
            ),
          ),
        ],
      ),
    );
  }
}

class _Section extends StatelessWidget {
  const _Section(this.title);

  final String title;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: 24, bottom: 8),
    child: Semantics(
      header: true,
      child: Text(
        title,
        style: TextStyle(
          fontFamily: MiBusTypography.titleFontFamily,
          fontWeight: FontWeight.w700,
          fontSize: 18,
        ),
      ),
    ),
  );
}
