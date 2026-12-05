import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/device/device_identity.dart';

void main() {
  group('DeviceIdentity.deviceModel', () {
    for (final (manufacturer, model, expected) in [
      ('samsung', 'SM-A055M', 'Samsung SM-A055M'),
      ('Xiaomi', 'Redmi Note 13', 'Xiaomi Redmi Note 13'),
      ('TECNO', 'TECNO KJ5', 'TECNO KJ5'),
      ('motorola', 'moto g54 5G', 'Motorola moto g54 5G'),
      (null, 'Pixel 7', 'Pixel 7'),
      ('Google', '', null),
      ('Google', null, null),
    ]) {
      test('$manufacturer + $model → $expected', () {
        final identity = DeviceIdentity(
          deviceId: 'device-1',
          manufacturer: manufacturer,
          model: model,
        );
        expect(identity.deviceModel, expected);
      });
    }
  });
}
