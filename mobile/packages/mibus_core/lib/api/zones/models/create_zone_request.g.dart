// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_zone_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateZoneRequest _$CreateZoneRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'geometry'],
    disallowNullValues: const ['name', 'geometry'],
  );
  return CreateZoneRequest(
    name: json['name'] as String,
    geometry: PolygonGeometry.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    additionalProperties:
        CreateZoneRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateZoneRequest._readExtras(
            CreateZoneRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateZoneRequestToJson(CreateZoneRequest instance) =>
    <String, dynamic>{
      'name': instance.name,
      'geometry': instance.geometry.toJson(),
    };
