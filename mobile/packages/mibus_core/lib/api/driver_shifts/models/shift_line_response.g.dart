// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_line_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftLineResponse _$ShiftLineResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'code', 'name'],
    disallowNullValues: const ['id', 'code', 'name'],
  );
  return ShiftLineResponse(
    id: json['id'] as String,
    code: json['code'] as String,
    name: json['name'] as String,
    additionalProperties:
        ShiftLineResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftLineResponse._readExtras(
            ShiftLineResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftLineResponseToJson(ShiftLineResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'code': instance.code,
      'name': instance.name,
    };
