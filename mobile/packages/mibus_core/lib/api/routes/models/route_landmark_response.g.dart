// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'route_landmark_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RouteLandmarkResponse _$RouteLandmarkResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'name', 'point', 'progressM'],
    disallowNullValues: const ['id', 'name', 'point', 'progressM'],
  );
  return RouteLandmarkResponse(
    id: json['id'] as String,
    name: json['name'] as String,
    point: PointGeometry.fromJson(json['point'] as Map<String, dynamic>),
    progressM: RouteLandmarkResponse._read_progressM(json['progressM']),
    additionalProperties:
        RouteLandmarkResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : RouteLandmarkResponse._readExtras(
            RouteLandmarkResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RouteLandmarkResponseToJson(
  RouteLandmarkResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'name': instance.name,
  'point': instance.point.toJson(),
  'progressM': ?RouteLandmarkResponse._write_progressM(instance.progressM),
};
