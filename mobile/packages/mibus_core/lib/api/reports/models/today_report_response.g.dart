// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'today_report_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TodayReportResponse _$TodayReportResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'date',
      'completedTrips',
      'incompleteTrips',
      'pendingTrips',
      'byBus',
    ],
    disallowNullValues: const [
      'date',
      'completedTrips',
      'incompleteTrips',
      'pendingTrips',
      'byBus',
    ],
  );
  return TodayReportResponse(
    date: json['date'] as String,
    completedTrips: TodayReportResponse._read_completedTrips(
      json['completedTrips'],
    ),
    incompleteTrips: TodayReportResponse._read_incompleteTrips(
      json['incompleteTrips'],
    ),
    pendingTrips: TodayReportResponse._read_pendingTrips(json['pendingTrips']),
    byBus: (json['byBus'] as List<dynamic>)
        .map((e) => BusTripsTodayResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        TodayReportResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : TodayReportResponse._readExtras(
            TodayReportResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TodayReportResponseToJson(
  TodayReportResponse instance,
) => <String, dynamic>{
  'date': instance.date,
  'completedTrips': ?TodayReportResponse._write_completedTrips(
    instance.completedTrips,
  ),
  'incompleteTrips': ?TodayReportResponse._write_incompleteTrips(
    instance.incompleteTrips,
  ),
  'pendingTrips': ?TodayReportResponse._write_pendingTrips(
    instance.pendingTrips,
  ),
  'byBus': instance.byBus.map((e) => e.toJson()).toList(),
};
