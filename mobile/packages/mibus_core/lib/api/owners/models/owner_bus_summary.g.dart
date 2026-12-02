// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'owner_bus_summary.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

OwnerBusSummary _$OwnerBusSummaryFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'lineId',
      'lineCode',
      'plate',
      'internalNumber',
      'status',
    ],
    disallowNullValues: const [
      'id',
      'lineId',
      'lineCode',
      'plate',
      'internalNumber',
      'status',
    ],
  );
  return OwnerBusSummary(
    id: json['id'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    plate: json['plate'] as String,
    internalNumber: json['internalNumber'] as String,
    status: OwnerBusSummary._read_status(json['status']),
    additionalProperties:
        OwnerBusSummary._extras(json, 'additionalProperties') == null
        ? const {}
        : OwnerBusSummary._readExtras(
            OwnerBusSummary._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$OwnerBusSummaryToJson(OwnerBusSummary instance) =>
    <String, dynamic>{
      'id': instance.id,
      'lineId': instance.lineId,
      'lineCode': instance.lineCode,
      'plate': instance.plate,
      'internalNumber': instance.internalNumber,
      'status': ?OwnerBusSummary._write_status(instance.status),
    };
