// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'route_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RouteSummaryResponse _$RouteSummaryResponseFromJson(Map<String, dynamic> json) {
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
      'landmarkCount',
      'publishedByName',
      'publishedAt',
      'createdAt',
      'updatedAt',
    ],
    disallowNullValues: const [
      'id',
      'lineId',
      'lineCode',
      'direction',
      'version',
      'status',
      'lengthM',
      'landmarkCount',
      'createdAt',
      'updatedAt',
    ],
  );
  return RouteSummaryResponse(
    id: json['id'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    direction: RouteSummaryResponse._read_direction(json['direction']),
    version: RouteSummaryResponse._read_version(json['version']),
    status: RouteSummaryResponse._read_status(json['status']),
    lengthM: RouteSummaryResponse._read_lengthM(json['lengthM']),
    landmarkCount: RouteSummaryResponse._read_landmarkCount(
      json['landmarkCount'],
    ),
    publishedByName: json['publishedByName'] as String?,
    publishedAt: RouteSummaryResponse._read_publishedAt(json['publishedAt']),
    createdAt: RouteSummaryResponse._read_createdAt(json['createdAt']),
    updatedAt: RouteSummaryResponse._read_updatedAt(json['updatedAt']),
    additionalProperties:
        RouteSummaryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : RouteSummaryResponse._readExtras(
            RouteSummaryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RouteSummaryResponseToJson(
  RouteSummaryResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'lineId': instance.lineId,
  'lineCode': instance.lineCode,
  'direction': ?RouteSummaryResponse._write_direction(instance.direction),
  'version': ?RouteSummaryResponse._write_version(instance.version),
  'status': ?RouteSummaryResponse._write_status(instance.status),
  'lengthM': ?RouteSummaryResponse._write_lengthM(instance.lengthM),
  'landmarkCount': ?RouteSummaryResponse._write_landmarkCount(
    instance.landmarkCount,
  ),
  'publishedByName': instance.publishedByName,
  'publishedAt': RouteSummaryResponse._write_publishedAt(instance.publishedAt),
  'createdAt': ?RouteSummaryResponse._write_createdAt(instance.createdAt),
  'updatedAt': ?RouteSummaryResponse._write_updatedAt(instance.updatedAt),
};
