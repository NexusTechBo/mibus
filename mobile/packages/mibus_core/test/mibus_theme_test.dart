import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

Size? _minimum(ButtonStyle? style) => style?.minimumSize?.resolve({});

void main() {
  group('buildMiBusTheme', () {
    test('gives the passenger 44 dp touch targets', () {
      final theme = buildMiBusTheme(MiBusThemeMetrics.passenger);

      expect(_minimum(theme.filledButtonTheme.style), const Size(44, 44));
      expect(_minimum(theme.outlinedButtonTheme.style), const Size(44, 44));
      expect(_minimum(theme.textButtonTheme.style), const Size(44, 44));
    });

    test('gives the driver 64 dp touch targets and larger text', () {
      final theme = buildMiBusTheme(MiBusThemeMetrics.driver);

      expect(_minimum(theme.filledButtonTheme.style), const Size(64, 64));
      expect(_minimum(theme.outlinedButtonTheme.style), const Size(64, 64));
      expect(_minimum(theme.textButtonTheme.style), const Size(64, 64));
      expect(theme.textTheme.bodyLarge!.fontSize, 18);
      expect(theme.textTheme.headlineMedium!.fontSize, 28);
      expect(theme.appBarTheme.titleTextStyle!.fontSize, 22);
    });

    test('uses the MiBus colors and fonts in both apps', () {
      for (final metrics in [
        MiBusThemeMetrics.passenger,
        MiBusThemeMetrics.driver,
      ]) {
        final theme = buildMiBusTheme(metrics);

        expect(theme.colorScheme.primary, MiBusColors.primary);
        expect(theme.colorScheme.secondary, MiBusColors.bus);
        expect(theme.scaffoldBackgroundColor, MiBusColors.background);
        expect(
          theme.textTheme.bodyMedium!.fontFamily,
          MiBusTypography.bodyFontFamily,
        );
        expect(
          theme.textTheme.headlineSmall!.fontFamily,
          MiBusTypography.titleFontFamily,
        );
      }
    });
  });
}
