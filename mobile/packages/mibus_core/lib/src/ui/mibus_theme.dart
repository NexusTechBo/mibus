import 'package:material_ui/material_ui.dart';

import 'mibus_colors.dart';
import 'mibus_typography.dart';

final class MiBusThemeMetrics {
  const MiBusThemeMetrics({
    required this.minTouch,
    required this.headlineMedium,
    required this.headlineSmall,
    required this.titleLarge,
    required this.bodyLarge,
    required this.bodyMedium,
    required this.bodySmall,
    required this.labelLarge,
    required this.appBarTitle,
    required this.primaryButtonText,
    required this.secondaryButtonText,
    required this.inputPadding,
  });

  static const MiBusThemeMetrics passenger = MiBusThemeMetrics(
    minTouch: 44,
    headlineMedium: 26,
    headlineSmall: 22,
    titleLarge: 18,
    bodyLarge: 16,
    bodyMedium: 14,
    bodySmall: 13,
    labelLarge: 14,
    appBarTitle: 20,
    primaryButtonText: 16,
    secondaryButtonText: 15,
    inputPadding: EdgeInsets.symmetric(horizontal: 14, vertical: 12),
  );

  static const MiBusThemeMetrics driver = MiBusThemeMetrics(
    minTouch: 64,
    headlineMedium: 28,
    headlineSmall: 24,
    titleLarge: 20,
    bodyLarge: 18,
    bodyMedium: 16,
    bodySmall: 14,
    labelLarge: 15,
    appBarTitle: 22,
    primaryButtonText: 20,
    secondaryButtonText: 18,
    inputPadding: EdgeInsets.symmetric(horizontal: 18, vertical: 20),
  );

  final double minTouch;
  final double headlineMedium;
  final double headlineSmall;
  final double titleLarge;
  final double bodyLarge;
  final double bodyMedium;
  final double bodySmall;
  final double labelLarge;
  final double appBarTitle;
  final double primaryButtonText;
  final double secondaryButtonText;
  final EdgeInsets inputPadding;
}

ThemeData buildMiBusTheme(MiBusThemeMetrics metrics) {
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
  final minTouch = Size(metrics.minTouch, metrics.minTouch);
  final buttonText = TextStyle(
    fontFamily: body,
    fontSize: metrics.primaryButtonText,
    fontWeight: FontWeight.w700,
  );
  final secondaryButtonText = buttonText.copyWith(
    fontSize: metrics.secondaryButtonText,
  );
  const inputRadius = BorderRadius.all(Radius.circular(14));
  return base.copyWith(
    textTheme: text.copyWith(
      headlineMedium: text.headlineMedium?.copyWith(
        fontFamily: title,
        fontSize: metrics.headlineMedium,
        fontWeight: FontWeight.w700,
        letterSpacing: -0.4,
      ),
      headlineSmall: text.headlineSmall?.copyWith(
        fontFamily: title,
        fontSize: metrics.headlineSmall,
        fontWeight: FontWeight.w700,
      ),
      titleLarge: text.titleLarge?.copyWith(
        fontSize: metrics.titleLarge,
        fontWeight: FontWeight.w700,
      ),
      bodyLarge: text.bodyLarge?.copyWith(fontSize: metrics.bodyLarge),
      bodyMedium: text.bodyMedium?.copyWith(fontSize: metrics.bodyMedium),
      bodySmall: text.bodySmall?.copyWith(
        fontSize: metrics.bodySmall,
        color: MiBusColors.muted,
      ),
      labelLarge: text.labelLarge?.copyWith(
        fontSize: metrics.labelLarge,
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
        fontSize: metrics.appBarTitle,
        fontWeight: FontWeight.w700,
        color: MiBusColors.ink,
      ),
    ),
    filledButtonTheme: FilledButtonThemeData(
      style: FilledButton.styleFrom(
        minimumSize: minTouch,
        shape: buttonShape,
        textStyle: buttonText,
      ),
    ),
    outlinedButtonTheme: OutlinedButtonThemeData(
      style: OutlinedButton.styleFrom(
        minimumSize: minTouch,
        shape: buttonShape,
        foregroundColor: MiBusColors.primary,
        backgroundColor: MiBusColors.surface,
        side: const BorderSide(color: MiBusColors.borderInput),
        textStyle: secondaryButtonText,
      ),
    ),
    textButtonTheme: TextButtonThemeData(
      style: TextButton.styleFrom(
        minimumSize: minTouch,
        foregroundColor: MiBusColors.primary,
        textStyle: secondaryButtonText,
      ),
    ),
    navigationBarTheme: NavigationBarThemeData(
      height: 72,
      backgroundColor: MiBusColors.surface,
      surfaceTintColor: Colors.transparent,
      indicatorColor: MiBusColors.primarySoft,
      labelTextStyle: WidgetStateProperty.resolveWith(
        (states) => TextStyle(
          fontFamily: body,
          fontSize: 12,
          fontWeight: states.contains(WidgetState.selected)
              ? FontWeight.w600
              : FontWeight.w500,
          color: states.contains(WidgetState.selected)
              ? MiBusColors.primary
              : MiBusColors.muted,
        ),
      ),
      iconTheme: WidgetStateProperty.resolveWith(
        (states) => IconThemeData(
          size: 22,
          color: states.contains(WidgetState.selected)
              ? MiBusColors.primary
              : MiBusColors.muted,
        ),
      ),
    ),
    inputDecorationTheme: InputDecorationTheme(
      filled: true,
      fillColor: MiBusColors.surface,
      contentPadding: metrics.inputPadding,
      border: const OutlineInputBorder(
        borderRadius: inputRadius,
        borderSide: BorderSide(color: MiBusColors.borderInput),
      ),
      enabledBorder: const OutlineInputBorder(
        borderRadius: inputRadius,
        borderSide: BorderSide(color: MiBusColors.borderInput),
      ),
      focusedBorder: const OutlineInputBorder(
        borderRadius: inputRadius,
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
