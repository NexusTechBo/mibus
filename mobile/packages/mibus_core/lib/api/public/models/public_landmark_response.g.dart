// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_landmark_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicLandmarkResponse _$PublicLandmarkResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'point', 'progressM'],
    disallowNullValues: const ['name', 'point', 'progressM'],
  );
  return PublicLandmarkResponse(
    name: json['name'] as String,
    point: PointGeometry.fromJson(json['point'] as Map<String, dynamic>),
    progressM: PublicLandmarkResponse._read_progressM(json['progressM']),
    additionalProperties:
        PublicLandmarkResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicLandmarkResponse._readExtras(
            PublicLandmarkResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicLandmarkResponseToJson(
  PublicLandmarkResponse instance,
) => <String, dynamic>{
  'name': instance.name,
  'point': instance.point.toJson(),
  'progressM': ?PublicLandmarkResponse._write_progressM(instance.progressM),
};
