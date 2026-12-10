import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../permissions/permissions_refresh_on_resume.dart';
import '../shift/shift_lifecycle.dart';
import 'router.dart';
import 'theme.dart';

class ChoferApp extends ConsumerWidget {
  const ChoferApp({super.key});

  static const Locale locale = Locale('es', 'BO');

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return MaterialApp.router(
      title: 'MiBus Chofer',
      debugShowCheckedModeBanner: false,
      theme: buildChoferTheme(),
      themeMode: ThemeMode.light,
      locale: locale,
      supportedLocales: const [locale],
      localizationsDelegates: GlobalMaterialLocalizations.delegates,
      routerConfig: ref.watch(routerProvider),
      builder: (context, child) => PermissionsRefreshOnResume(
        child: ShiftLifecycle(child: child ?? const SizedBox.shrink()),
      ),
    );
  }
}
