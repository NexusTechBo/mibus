// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'operations_report_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

OperationsReportResponse _$OperationsReportResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'from',
      'to',
      'lineId',
      'lineCode',
      'generatedAt',
      'totals',
      'days',
      'headways',
      'buses',
      'drivers',
    ],
    disallowNullValues: const [
      'from',
      'to',
      'generatedAt',
      'totals',
      'days',
      'headways',
      'buses',
      'drivers',
    ],
  );
  return OperationsReportResponse(
    from: json['from'] as String,
    to: json['to'] as String,
    lineId: json['lineId'] as String?,
    lineCode: json['lineCode'] as String?,
    generatedAt: OperationsReportResponse._read_generatedAt(
      json['generatedAt'],
    ),
    totals: OperationsTotalsResponse.fromJson(
      json['totals'] as Map<String, dynamic>,
    ),
    days: (json['days'] as List<dynamic>)
        .map((e) => OperationsDayResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    headways: (json['headways'] as List<dynamic>)
        .map((e) => HeadwayResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    buses: (json['buses'] as List<dynamic>)
        .map((e) => BusOperationsResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    drivers: (json['drivers'] as List<dynamic>)
        .map(
          (e) => DriverOperationsResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    additionalProperties:
        OperationsReportResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : OperationsReportResponse._readExtras(
            OperationsReportResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$OperationsReportResponseToJson(
  OperationsReportResponse instance,
) => <String, dynamic>{
  'from': instance.from,
  'to': instance.to,
  'lineId': instance.lineId,
  'lineCode': instance.lineCode,
  'generatedAt': ?OperationsReportResponse._write_generatedAt(
    instance.generatedAt,
  ),
  'totals': instance.totals.toJson(),
  'days': instance.days.map((e) => e.toJson()).toList(),
  'headways': instance.headways.map((e) => e.toJson()).toList(),
  'buses': instance.buses.map((e) => e.toJson()).toList(),
  'drivers': instance.drivers.map((e) => e.toJson()).toList(),
};
