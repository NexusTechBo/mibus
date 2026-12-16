// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'line_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

LineResponse _$LineResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'code',
      'name',
      'color',
      'active',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'code',
      'name',
      'color',
      'active',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return LineResponse(
    id: json['id'] as String,
    code: json['code'] as String,
    name: json['name'] as String,
    color: json['color'] as String,
    active: json['active'] as bool,
    createdAt: LineResponse._read_createdAt(json['createdAt']),
    updatedAt: LineResponse._read_updatedAt(json['updatedAt']),
    version: LineResponse._read_version(json['version']),
    additionalProperties:
        LineResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : LineResponse._readExtras(
            LineResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$LineResponseToJson(LineResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'code': instance.code,
      'name': instance.name,
      'color': instance.color,
      'active': instance.active,
      'createdAt': ?LineResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?LineResponse._write_updatedAt(instance.updatedAt),
      'version': ?LineResponse._write_version(instance.version),
    };
