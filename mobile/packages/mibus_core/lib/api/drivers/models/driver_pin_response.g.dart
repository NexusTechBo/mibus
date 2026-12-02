// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_pin_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverPinResponse _$DriverPinResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['pin'],
    disallowNullValues: const ['pin'],
  );
  return DriverPinResponse(
    pin: json['pin'] as String,
    additionalProperties:
        DriverPinResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverPinResponse._readExtras(
            DriverPinResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverPinResponseToJson(DriverPinResponse instance) =>
    <String, dynamic>{'pin': instance.pin};
