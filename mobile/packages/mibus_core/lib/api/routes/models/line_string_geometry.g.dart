// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'line_string_geometry.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

LineStringGeometry _$LineStringGeometryFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['type', 'coordinates'],
    disallowNullValues: const ['type', 'coordinates'],
  );
  return LineStringGeometry(
    type: LineStringGeometry._read_type(json['type']),
    coordinates: (json['coordinates'] as List<dynamic>)
        .map((e) => (e as List<dynamic>).map((e) => e as num).toList())
        .toList(),
    additionalProperties:
        LineStringGeometry._extras(json, 'additionalProperties') == null
        ? const {}
        : LineStringGeometry._readExtras(
            LineStringGeometry._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$LineStringGeometryToJson(LineStringGeometry instance) =>
    <String, dynamic>{
      'type': ?LineStringGeometry._write_type(instance.type),
      'coordinates': instance.coordinates,
    };
