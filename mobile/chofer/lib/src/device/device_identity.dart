import 'package:device_info_plus/device_info_plus.dart';

import '../storage/local_db.dart';
import '../tracking/session_id.dart';

final class DeviceIdentity {
  const DeviceIdentity({required this.deviceId, this.manufacturer, this.model});

  static const String deviceIdKey = 'deviceId';

  final String deviceId;

  final String? manufacturer;

  final String? model;

  String? get deviceModel {
    final model = this.model?.trim();
    if (model == null || model.isEmpty) return null;
    final maker = _capitalize(manufacturer?.trim() ?? '');
    if (maker.isEmpty || model.toLowerCase().startsWith(maker.toLowerCase())) {
      return model;
    }
    return '$maker $model';
  }

  static String loadOrCreateDeviceId(
    KeyValueStore kv, {
    String Function() generate = generateUuidV4,
  }) {
    final existing = kv.read(deviceIdKey);
    if (existing != null && existing.isNotEmpty) return existing;
    final created = generate();
    kv.write(deviceIdKey, created);
    return created;
  }

  static Future<DeviceIdentity> load(
    KeyValueStore kv, {
    DeviceInfoPlugin? plugin,
  }) async {
    final deviceId = loadOrCreateDeviceId(kv);
    try {
      final info = await (plugin ?? DeviceInfoPlugin()).androidInfo;
      return DeviceIdentity(
        deviceId: deviceId,
        manufacturer: info.manufacturer,
        model: info.model,
      );
    } on Exception {
      return DeviceIdentity(deviceId: deviceId);
    }
  }
}

String _capitalize(String value) => value.isEmpty
    ? value
    : '${value[0].toUpperCase()}${value.substring(1).toLowerCase()}';
