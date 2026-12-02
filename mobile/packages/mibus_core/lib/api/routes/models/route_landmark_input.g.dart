// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'route_landmark_input.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RouteLandmarkInput _$RouteLandmarkInputFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'point'],
    disallowNullValues: const ['name', 'point'],
  );
  return RouteLandmarkInput(
    name: json['name'] as String,
    point: PointGeometry.fromJson(json['point'] as Map<String, dynamic>),
    additionalProperties:
        RouteLandmarkInput._extras(json, 'additionalProperties') == null
        ? const {}
        : RouteLandmarkInput._readExtras(
            RouteLandmarkInput._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RouteLandmarkInputToJson(RouteLandmarkInput instance) =>
    <String, dynamic>{'name': instance.name, 'point': instance.point.toJson()};
