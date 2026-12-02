// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'point_geometry.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PointGeometry _$PointGeometryFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['type', 'coordinates'],
    disallowNullValues: const ['type', 'coordinates'],
  );
  return PointGeometry(
    type: PointGeometry._read_type(json['type']),
    coordinates: (json['coordinates'] as List<dynamic>)
        .map((e) => e as num)
        .toList(),
    additionalProperties:
        PointGeometry._extras(json, 'additionalProperties') == null
        ? const {}
        : PointGeometry._readExtras(
            PointGeometry._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PointGeometryToJson(PointGeometry instance) =>
    <String, dynamic>{
      'type': ?PointGeometry._write_type(instance.type),
      'coordinates': instance.coordinates,
    };
