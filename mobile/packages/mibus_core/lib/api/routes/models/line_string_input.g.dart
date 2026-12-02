// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'line_string_input.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

LineStringInput _$LineStringInputFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['type'],
    disallowNullValues: const ['type'],
  );
  return LineStringInput(
    type: LineStringInput._read_type(json['type']),
    coordinates: (json['coordinates'] as List<dynamic>?)
        ?.map((e) => (e as List<dynamic>).map((e) => e as num).toList())
        .toList(),
    geometry: json['geometry'] == null
        ? null
        : LineStringGeometry.fromJson(json['geometry'] as Map<String, dynamic>),
    additionalProperties:
        LineStringInput._extras(json, 'additionalProperties') == null
        ? const {}
        : LineStringInput._readExtras(
            LineStringInput._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$LineStringInputToJson(LineStringInput instance) =>
    <String, dynamic>{
      'type': ?LineStringInput._write_type(instance.type),
      'coordinates': ?instance.coordinates,
      'geometry': ?instance.geometry?.toJson(),
    };
