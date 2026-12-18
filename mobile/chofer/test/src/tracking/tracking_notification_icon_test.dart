import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/tracking_notification.dart';

void main() {
  test('the tracking notification icon is declared in the manifest', () {
    final manifest = File('android/app/src/main/AndroidManifest.xml')
        .readAsStringSync();
    final declaration = RegExp(
      '<meta-data\\s+android:name="'
      '${RegExp.escape(trackingNotificationIcon.metaDataName)}"'
      '\\s+android:resource="@drawable/ic_stat_mibus"\\s*/>',
    );

    expect(manifest, matches(declaration));
  });

  test('the tracking notification icon is a monochrome vector', () {
    final icon = File('android/app/src/main/res/drawable/ic_stat_mibus.xml')
        .readAsStringSync();
    final keep = File('android/app/src/main/res/raw/keep.xml')
        .readAsStringSync();

    expect(icon, contains('<vector'));
    expect(
      RegExp('android:fillColor="([^"]+)"')
          .allMatches(icon)
          .map((match) => match.group(1))
          .toSet(),
      {'#FFFFFFFF'},
    );
    expect(keep, contains('tools:keep="@drawable/ic_stat_mibus"'));
  });
}
