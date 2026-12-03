// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_driver_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftDriverResponse _$ShiftDriverResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'fullName'],
    disallowNullValues: const ['id', 'fullName'],
  );
  return ShiftDriverResponse(
    id: json['id'] as String,
    fullName: json['fullName'] as String,
    additionalProperties:
        ShiftDriverResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftDriverResponse._readExtras(
            ShiftDriverResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftDriverResponseToJson(
  ShiftDriverResponse instance,
) => <String, dynamic>{'id': instance.id, 'fullName': instance.fullName};
