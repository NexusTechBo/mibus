// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'route_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RouteResponse _$RouteResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'lineId',
      'lineCode',
      'direction',
      'version',
      'status',
      'lengthM',
      'geometry',
      'landmarks',
      'warnings',
      'publishedBy',
      'publishedByName',
      'publishedAt',
      'createdAt',
      'updatedAt',
      'rowVersion',
    ],
    disallowNullValues: const [
      'id',
      'lineId',
      'lineCode',
      'direction',
      'version',
      'status',
      'lengthM',
      'geometry',
      'landmarks',
      'warnings',
      'createdAt',
      'updatedAt',
      'rowVersion',
    ],
  );
  return RouteResponse(
    id: json['id'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    direction: RouteResponse._read_direction(json['direction']),
    version: RouteResponse._read_version(json['version']),
    status: RouteResponse._read_status(json['status']),
    lengthM: RouteResponse._read_lengthM(json['lengthM']),
    geometry: LineStringGeometry.fromJson(
      json['geometry'] as Map<String, dynamic>,
    ),
    landmarks: (json['landmarks'] as List<dynamic>)
        .map((e) => RouteLandmarkResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    warnings: (json['warnings'] as List<dynamic>)
        .map((e) => RouteWarning.fromJson(e as Map<String, dynamic>))
        .toList(),
    publishedBy: json['publishedBy'] as String?,
    publishedByName: json['publishedByName'] as String?,
    publishedAt: RouteResponse._read_publishedAt(json['publishedAt']),
    createdAt: RouteResponse._read_createdAt(json['createdAt']),
    updatedAt: RouteResponse._read_updatedAt(json['updatedAt']),
    rowVersion: RouteResponse._read_rowVersion(json['rowVersion']),
    additionalProperties:
        RouteResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : RouteResponse._readExtras(
            RouteResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RouteResponseToJson(RouteResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'lineId': instance.lineId,
      'lineCode': instance.lineCode,
      'direction': ?RouteResponse._write_direction(instance.direction),
      'version': ?RouteResponse._write_version(instance.version),
      'status': ?RouteResponse._write_status(instance.status),
      'lengthM': ?RouteResponse._write_lengthM(instance.lengthM),
      'geometry': instance.geometry.toJson(),
      'landmarks': instance.landmarks.map((e) => e.toJson()).toList(),
      'warnings': instance.warnings.map((e) => e.toJson()).toList(),
      'publishedBy': instance.publishedBy,
      'publishedByName': instance.publishedByName,
      'publishedAt': RouteResponse._write_publishedAt(instance.publishedAt),
      'createdAt': ?RouteResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?RouteResponse._write_updatedAt(instance.updatedAt),
      'rowVersion': ?RouteResponse._write_rowVersion(instance.rowVersion),
    };
