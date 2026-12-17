// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'fare_table_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

FareTableSummaryResponse _$FareTableSummaryResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'lineId',
      'lineCode',
      'version',
      'status',
      'state',
      'effectiveFrom',
      'effectiveUntil',
      'segmentCount',
      'publishedByName',
      'publishedAt',
      'createdAt',
      'updatedAt',
    ],
    disallowNullValues: const [
      'id',
      'lineId',
      'lineCode',
      'version',
      'status',
      'state',
      'segmentCount',
      'createdAt',
      'updatedAt',
    ],
  );
  return FareTableSummaryResponse(
    id: json['id'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    version: FareTableSummaryResponse._read_version(json['version']),
    status: FareTableSummaryResponse._read_status(json['status']),
    state: FareTableSummaryResponse._read_state(json['state']),
    effectiveFrom: FareTableSummaryResponse._read_effectiveFrom(
      json['effectiveFrom'],
    ),
    effectiveUntil: FareTableSummaryResponse._read_effectiveUntil(
      json['effectiveUntil'],
    ),
    segmentCount: FareTableSummaryResponse._read_segmentCount(
      json['segmentCount'],
    ),
    publishedByName: json['publishedByName'] as String?,
    publishedAt: FareTableSummaryResponse._read_publishedAt(
      json['publishedAt'],
    ),
    createdAt: FareTableSummaryResponse._read_createdAt(json['createdAt']),
    updatedAt: FareTableSummaryResponse._read_updatedAt(json['updatedAt']),
    additionalProperties:
        FareTableSummaryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : FareTableSummaryResponse._readExtras(
            FareTableSummaryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$FareTableSummaryResponseToJson(
  FareTableSummaryResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'lineId': instance.lineId,
  'lineCode': instance.lineCode,
  'version': ?FareTableSummaryResponse._write_version(instance.version),
  'status': ?FareTableSummaryResponse._write_status(instance.status),
  'state': ?FareTableSummaryResponse._write_state(instance.state),
  'effectiveFrom': FareTableSummaryResponse._write_effectiveFrom(
    instance.effectiveFrom,
  ),
  'effectiveUntil': FareTableSummaryResponse._write_effectiveUntil(
    instance.effectiveUntil,
  ),
  'segmentCount': ?FareTableSummaryResponse._write_segmentCount(
    instance.segmentCount,
  ),
  'publishedByName': instance.publishedByName,
  'publishedAt': FareTableSummaryResponse._write_publishedAt(
    instance.publishedAt,
  ),
  'createdAt': ?FareTableSummaryResponse._write_createdAt(instance.createdAt),
  'updatedAt': ?FareTableSummaryResponse._write_updatedAt(instance.updatedAt),
};
