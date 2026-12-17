// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'fare_table_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

FareTableResponse _$FareTableResponseFromJson(Map<String, dynamic> json) {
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
      'categories',
      'rules',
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
      'version',
      'status',
      'state',
      'categories',
      'rules',
      'warnings',
      'createdAt',
      'updatedAt',
      'rowVersion',
    ],
  );
  return FareTableResponse(
    id: json['id'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    version: FareTableResponse._read_version(json['version']),
    status: FareTableResponse._read_status(json['status']),
    state: FareTableResponse._read_state(json['state']),
    effectiveFrom: FareTableResponse._read_effectiveFrom(json['effectiveFrom']),
    effectiveUntil: FareTableResponse._read_effectiveUntil(
      json['effectiveUntil'],
    ),
    categories: (json['categories'] as List<dynamic>)
        .map((e) => FareCategoryResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    rules: (json['rules'] as List<dynamic>)
        .map((e) => FareRuleResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    warnings: (json['warnings'] as List<dynamic>)
        .map((e) => FareWarning.fromJson(e as Map<String, dynamic>))
        .toList(),
    publishedBy: json['publishedBy'] as String?,
    publishedByName: json['publishedByName'] as String?,
    publishedAt: FareTableResponse._read_publishedAt(json['publishedAt']),
    createdAt: FareTableResponse._read_createdAt(json['createdAt']),
    updatedAt: FareTableResponse._read_updatedAt(json['updatedAt']),
    rowVersion: FareTableResponse._read_rowVersion(json['rowVersion']),
    additionalProperties:
        FareTableResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : FareTableResponse._readExtras(
            FareTableResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$FareTableResponseToJson(FareTableResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'lineId': instance.lineId,
      'lineCode': instance.lineCode,
      'version': ?FareTableResponse._write_version(instance.version),
      'status': ?FareTableResponse._write_status(instance.status),
      'state': ?FareTableResponse._write_state(instance.state),
      'effectiveFrom': FareTableResponse._write_effectiveFrom(
        instance.effectiveFrom,
      ),
      'effectiveUntil': FareTableResponse._write_effectiveUntil(
        instance.effectiveUntil,
      ),
      'categories': instance.categories.map((e) => e.toJson()).toList(),
      'rules': instance.rules.map((e) => e.toJson()).toList(),
      'warnings': instance.warnings.map((e) => e.toJson()).toList(),
      'publishedBy': instance.publishedBy,
      'publishedByName': instance.publishedByName,
      'publishedAt': FareTableResponse._write_publishedAt(instance.publishedAt),
      'createdAt': ?FareTableResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?FareTableResponse._write_updatedAt(instance.updatedAt),
      'rowVersion': ?FareTableResponse._write_rowVersion(instance.rowVersion),
    };
