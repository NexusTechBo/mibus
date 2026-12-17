// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_route_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateRouteRequest _$UpdateRouteRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['geometry', 'rowVersion'],
    disallowNullValues: const ['geometry', 'rowVersion'],
  );
  return UpdateRouteRequest(
    geometry: LineStringInput.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    rowVersion: UpdateRouteRequest._read_rowVersion(json['rowVersion']),
    landmarks: (json['landmarks'] as List<dynamic>?)
        ?.map((e) => RouteLandmarkInput.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        UpdateRouteRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateRouteRequest._readExtras(
            UpdateRouteRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateRouteRequestToJson(UpdateRouteRequest instance) =>
    <String, dynamic>{
      'geometry': instance.geometry.toJson(),
      'rowVersion': ?UpdateRouteRequest._write_rowVersion(instance.rowVersion),
      'landmarks': ?instance.landmarks?.map((e) => e.toJson()).toList(),
    };
