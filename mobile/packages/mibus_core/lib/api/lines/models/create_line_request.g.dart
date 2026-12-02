// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_line_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateLineRequest _$CreateLineRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['code', 'name', 'color'],
    disallowNullValues: const ['code', 'name', 'color'],
  );
  return CreateLineRequest(
    code: json['code'] as String,
    name: json['name'] as String,
    color: json['color'] as String,
    additionalProperties:
        CreateLineRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateLineRequest._readExtras(
            CreateLineRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateLineRequestToJson(CreateLineRequest instance) =>
    <String, dynamic>{
      'code': instance.code,
      'name': instance.name,
      'color': instance.color,
    };
