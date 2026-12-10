import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

abstract final class ChoferSizes {
  static const double minTouch = 64;
  static const double primaryAction = 80;
  static const double keypadKey = 72;
  static const double bodyText = 18;
}

ThemeData buildChoferTheme() => buildMiBusTheme(MiBusThemeMetrics.driver);
