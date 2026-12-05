import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

abstract final class ChoferSizes {
  static const double minTouch = 64;
  static const double primaryAction = 80;
  static const double keypadKey = 72;
  static const double bodyText = 18;
}

ThemeData buildChoferTheme() {
  const scheme = ColorScheme(
    brightness: Brightness.light,
    primary: MiBusColors.primary,
    onPrimary: Colors.white,
    primaryContainer: MiBusColors.primarySoft,
    onPrimaryContainer: MiBusColors.primaryDark,
    secondary: MiBusColors.bus,
    onSecondary: MiBusColors.onBus,
    error: MiBusColors.dangerText,
    onError: Colors.white,
    errorContainer: MiBusColors.dangerBackground,
    onErrorContainer: MiBusColors.dangerText,
    surface: MiBusColors.surface,
    onSurface: MiBusColors.ink,
    onSurfaceVariant: MiBusColors.label,
    outline: MiBusColors.borderInput,
    outlineVariant: MiBusColors.border,
  );
  final body = MiBusTypography.bodyFontFamily;
  final title = MiBusTypography.titleFontFamily;
  final base = ThemeData(
    useMaterial3: true,
    colorScheme: scheme,
    fontFamily: body,
    scaffoldBackgroundColor: MiBusColors.background,
  );
  final text = base.textTheme.apply(
    bodyColor: MiBusColors.ink,
    displayColor: MiBusColors.ink,
  );
  const buttonShape = RoundedRectangleBorder(
    borderRadius: BorderRadius.all(Radius.circular(14)),
  );
  final buttonText = TextStyle(
    fontFamily: body,
    fontSize: 20,
    fontWeight: FontWeight.w700,
  );
  return base.copyWith(
    textTheme: text.copyWith(
      headlineMedium: text.headlineMedium?.copyWith(
        fontFamily: title,
        fontSize: 28,
        fontWeight: FontWeight.w700,
        letterSpacing: -0.4,
      ),
      headlineSmall: text.headlineSmall?.copyWith(
        fontFamily: title,
        fontSize: 24,
        fontWeight: FontWeight.w700,
      ),
      titleLarge: text.titleLarge?.copyWith(
        fontSize: 20,
        fontWeight: FontWeight.w700,
      ),
      bodyLarge: text.bodyLarge?.copyWith(fontSize: ChoferSizes.bodyText),
      bodyMedium: text.bodyMedium?.copyWith(fontSize: 16),
      bodySmall: text.bodySmall?.copyWith(
        fontSize: 14,
        color: MiBusColors.muted,
      ),
      labelLarge: text.labelLarge?.copyWith(
        fontSize: 15,
        fontWeight: FontWeight.w600,
        color: MiBusColors.label,
      ),
    ),
    appBarTheme: AppBarTheme(
      backgroundColor: MiBusColors.background,
      foregroundColor: MiBusColors.ink,
      elevation: 0,
      scrolledUnderElevation: 0,
      titleTextStyle: TextStyle(
        fontFamily: title,
        fontSize: 22,
        fontWeight: FontWeight.w700,
        color: MiBusColors.ink,
      ),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        minimumSize: const Size(ChoferSizes.minTouch, ChoferSizes.minTouch),
        shape: buttonShape,
        textStyle: buttonText,
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        minimumSize: const Size(ChoferSizes.minTouch, ChoferSizes.minTouch),
        shape: buttonShape,
        foregroundColor: MiBusColors.primary,
        backgroundColor: MiBusColors.surface,
        side: const BorderSide(color: MiBusColors.borderInput),
        textStyle: buttonText.copyWith(fontSize: 18),
      ),
    ),
    textButtonTheme: TextButtonThemeData(
      style: TextButton.styleFrom(
        minimumSize: const Size(ChoferSizes.minTouch, ChoferSizes.minTouch),
        foregroundColor: MiBusColors.primary,
        textStyle: buttonText.copyWith(fontSize: 18),
      ),
    ),
    inputDecorationTheme: const InputDecorationTheme(
      filled: true,
      fillColor: MiBusColors.surface,
      contentPadding: EdgeInsets.symmetric(horizontal: 18, vertical: 20),
      border: OutlineInputBorder(
        borderRadius: BorderRadius.all(Radius.circular(14)),
        borderSide: BorderSide(color: MiBusColors.borderInput),
      ),
      enabledBorder: OutlineInputBorder(
        borderRadius: BorderRadius.all(Radius.circular(14)),
        borderSide: BorderSide(color: MiBusColors.borderInput),
      ),
      focusedBorder: OutlineInputBorder(
        borderRadius: BorderRadius.all(Radius.circular(14)),
        borderSide: BorderSide(color: MiBusColors.primary, width: 2),
      ),
    ),
    cardTheme: const CardThemeData(
      color: MiBusColors.surface,
      elevation: 0,
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.all(Radius.circular(20)),
        side: BorderSide(color: MiBusColors.border),
      ),
    ),
    dividerTheme: const DividerThemeData(color: MiBusColors.divider),
  );
}
