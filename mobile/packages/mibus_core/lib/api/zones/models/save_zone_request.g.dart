// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'save_zone_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SaveZoneRequest _$SaveZoneRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'geometry'],
    disallowNullValues: const ['name', 'geometry'],
  );
  return SaveZoneRequest(
    name: json['name'] as String,
    geometry: PolygonGeometry.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    additionalProperties:
        SaveZoneRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : SaveZoneRequest._readExtras(
            SaveZoneRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$SaveZoneRequestToJson(SaveZoneRequest instance) =>
    <String, dynamic>{
      'name': instance.name,
      'geometry': instance.geometry.toJson(),
    };
