// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_device.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverDevice _$DriverDeviceFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['model', 'boundAt'],
    disallowNullValues: const ['boundAt'],
  );
  return DriverDevice(
    model: json['model'] as String?,
    boundAt: DriverDevice._read_boundAt(json['boundAt']),
    additionalProperties:
        DriverDevice._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverDevice._readExtras(
            DriverDevice._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverDeviceToJson(DriverDevice instance) =>
    <String, dynamic>{
      'model': instance.model,
      'boundAt': ?DriverDevice._write_boundAt(instance.boundAt),
    };
