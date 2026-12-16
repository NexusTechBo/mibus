// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_line_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateLineRequest _$UpdateLineRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['code', 'name', 'color', 'active', 'version'],
    disallowNullValues: const ['code', 'name', 'color', 'active', 'version'],
  );
  return UpdateLineRequest(
    code: json['code'] as String,
    name: json['name'] as String,
    color: json['color'] as String,
    active: json['active'] as bool,
    version: UpdateLineRequest._read_version(json['version']),
    additionalProperties:
        UpdateLineRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateLineRequest._readExtras(
            UpdateLineRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateLineRequestToJson(UpdateLineRequest instance) =>
    <String, dynamic>{
      'code': instance.code,
      'name': instance.name,
      'color': instance.color,
      'active': instance.active,
      'version': ?UpdateLineRequest._write_version(instance.version),
    };
