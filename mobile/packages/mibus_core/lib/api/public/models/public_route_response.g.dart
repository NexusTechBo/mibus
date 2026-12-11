// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_route_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicRouteResponse _$PublicRouteResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'direction',
      'version',
      'lengthM',
      'geometry',
      'landmarks',
      'fromName',
      'toName',
    ],
    disallowNullValues: const [
      'id',
      'direction',
      'version',
      'lengthM',
      'geometry',
      'landmarks',
    ],
  );
  return PublicRouteResponse(
    id: json['id'] as String,
    direction: PublicRouteResponse._read_direction(json['direction']),
    version: PublicRouteResponse._read_version(json['version']),
    lengthM: PublicRouteResponse._read_lengthM(json['lengthM']),
    geometry: LineStringGeometry.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    landmarks: (json['landmarks'] as List<dynamic>)
        .map((e) => PublicLandmarkResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    fromName: json['fromName'] as String?,
    toName: json['toName'] as String?,
    additionalProperties:
        PublicRouteResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicRouteResponse._readExtras(
            PublicRouteResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicRouteResponseToJson(
  PublicRouteResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'direction': ?PublicRouteResponse._write_direction(instance.direction),
  'version': ?PublicRouteResponse._write_version(instance.version),
  'lengthM': ?PublicRouteResponse._write_lengthM(instance.lengthM),
  'geometry': instance.geometry.toJson(),
  'landmarks': instance.landmarks.map((e) => e.toJson()).toList(),
  'fromName': instance.fromName,
  'toName': instance.toName,
};
