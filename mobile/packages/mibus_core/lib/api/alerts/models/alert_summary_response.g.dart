// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'alert_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AlertSummaryResponse _$AlertSummaryResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['open', 'openUnacknowledged', 'byType'],
    disallowNullValues: const ['open', 'openUnacknowledged', 'byType'],
  );
  return AlertSummaryResponse(
    open: AlertSummaryResponse._read_open(json['open']),
    openUnacknowledged: AlertSummaryResponse._read_openUnacknowledged(
      json['openUnacknowledged'],
    ),
    byType: AlertTypeCounts.fromJson(json['byType'] as Map<String, dynamic>),
    additionalProperties:
        AlertSummaryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : AlertSummaryResponse._readExtras(
            AlertSummaryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$AlertSummaryResponseToJson(
  AlertSummaryResponse instance,
) => <String, dynamic>{
  'open': ?AlertSummaryResponse._write_open(instance.open),
  'openUnacknowledged': ?AlertSummaryResponse._write_openUnacknowledged(
    instance.openUnacknowledged,
  ),
  'byType': instance.byType.toJson(),
};
