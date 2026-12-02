// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'polygon_geometry.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PolygonGeometry _$PolygonGeometryFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['type', 'coordinates'],
    disallowNullValues: const ['type', 'coordinates'],
  );
  return PolygonGeometry(
    type: PolygonGeometry._read_type(json['type']),
    coordinates: (json['coordinates'] as List<dynamic>)
        .map(
          (e) => (e as List<dynamic>)
              .map((e) => (e as List<dynamic>).map((e) => e as num).toList())
              .toList(),
        )
        .toList(),
    additionalProperties:
        PolygonGeometry._extras(json, 'additionalProperties') == null
        ? const {}
        : PolygonGeometry._readExtras(
            PolygonGeometry._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PolygonGeometryToJson(PolygonGeometry instance) =>
    <String, dynamic>{
      'type': ?PolygonGeometry._write_type(instance.type),
      'coordinates': instance.coordinates,
    };
