import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'router.dart';

class PasajeroApp extends ConsumerWidget {
  const PasajeroApp({super.key});

  static const Locale locale = Locale('es', 'BO');

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return MaterialApp.router(
      title: 'MiBus',
      debugShowCheckedModeBanner: false,
      theme: buildMiBusTheme(MiBusThemeMetrics.passenger),
      themeMode: ThemeMode.light,
      locale: locale,
      supportedLocales: const [locale],
      localizationsDelegates: GlobalMaterialLocalizations.delegates,
      routerConfig: ref.watch(routerProvider),
    );
  }
}
