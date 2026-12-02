// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_route_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateRouteRequest _$CreateRouteRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['lineId', 'direction', 'geometry'],
    disallowNullValues: const ['lineId', 'direction', 'geometry'],
  );
  return CreateRouteRequest(
    lineId: json['lineId'] as String,
    direction: CreateRouteRequest._read_direction(json['direction']),
    geometry: LineStringInput.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    landmarks: (json['landmarks'] as List<dynamic>?)
        ?.map((e) => RouteLandmarkInput.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        CreateRouteRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateRouteRequest._readExtras(
            CreateRouteRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateRouteRequestToJson(CreateRouteRequest instance) =>
    <String, dynamic>{
      'lineId': instance.lineId,
      'direction': ?CreateRouteRequest._write_direction(instance.direction),
      'geometry': instance.geometry.toJson(),
      'landmarks': ?instance.landmarks?.map((e) => e.toJson()).toList(),
    };
