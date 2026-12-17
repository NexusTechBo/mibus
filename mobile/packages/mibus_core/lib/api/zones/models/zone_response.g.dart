// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'zone_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ZoneResponse _$ZoneResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'name',
      'status',
      'geometry',
      'areaM2',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'name',
      'status',
      'geometry',
      'areaM2',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return ZoneResponse(
    id: json['id'] as String,
    name: json['name'] as String,
    status: ZoneResponse._read_status(json['status']),
    geometry: PolygonGeometry.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    areaM2: ZoneResponse._read_areaM2(json['areaM2']),
    createdAt: ZoneResponse._read_createdAt(json['createdAt']),
    updatedAt: ZoneResponse._read_updatedAt(json['updatedAt']),
    version: ZoneResponse._read_version(json['version']),
    additionalProperties:
        ZoneResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ZoneResponse._readExtras(
            ZoneResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ZoneResponseToJson(ZoneResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'name': instance.name,
      'status': ?ZoneResponse._write_status(instance.status),
      'geometry': instance.geometry.toJson(),
      'areaM2': ?ZoneResponse._write_areaM2(instance.areaM2),
      'createdAt': ?ZoneResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?ZoneResponse._write_updatedAt(instance.updatedAt),
      'version': ?ZoneResponse._write_version(instance.version),
    };
