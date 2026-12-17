// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_zone_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateZoneRequest _$UpdateZoneRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'geometry', 'version'],
    disallowNullValues: const ['name', 'geometry', 'version'],
  );
  return UpdateZoneRequest(
    name: json['name'] as String,
    geometry: PolygonGeometry.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    version: UpdateZoneRequest._read_version(json['version']),
    additionalProperties:
        UpdateZoneRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateZoneRequest._readExtras(
            UpdateZoneRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateZoneRequestToJson(UpdateZoneRequest instance) =>
    <String, dynamic>{
      'name': instance.name,
      'geometry': instance.geometry.toJson(),
      'version': ?UpdateZoneRequest._write_version(instance.version),
    };
