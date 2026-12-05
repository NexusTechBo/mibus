import 'package:flutter/foundation.dart';
import 'package:flutter/painting.dart';
import 'package:flutter/services.dart';

abstract final class MiBusTypography {
  static const String package = 'mibus_core';

  static const String bodyFamily = 'Inter';

  static const String titleFamily = 'SpaceGrotesk';

  static const TextStyle body = TextStyle(
    fontFamily: bodyFamily,
    package: package,
  );

  static const TextStyle title = TextStyle(
    fontFamily: titleFamily,
    package: package,
    fontWeight: FontWeight.w700,
  );

  static String get bodyFontFamily => 'packages/$package/$bodyFamily';

  static String get titleFontFamily => 'packages/$package/$titleFamily';

  static bool _licensesRegistered = false;

  static void registerLicenses() {
    if (_licensesRegistered) return;
    _licensesRegistered = true;
    LicenseRegistry.addLicense(() async* {
      for (final (family, file) in const [
        ('Inter', 'OFL-Inter.txt'),
        ('Space Grotesk', 'OFL-SpaceGrotesk.txt'),
      ]) {
        final text = await rootBundle.loadString(
          'packages/$package/assets/fonts/$file',
        );
        yield LicenseEntryWithLineBreaks([family], text);
      }
    });
  }
}
