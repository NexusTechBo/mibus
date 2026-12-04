// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'report_occupancy_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ReportOccupancyRequest _$ReportOccupancyRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['level'],
    disallowNullValues: const ['level'],
  );
  return ReportOccupancyRequest(
    level: ReportOccupancyRequest._read_level(json['level']),
    additionalProperties:
        ReportOccupancyRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : ReportOccupancyRequest._readExtras(
            ReportOccupancyRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ReportOccupancyRequestToJson(
  ReportOccupancyRequest instance,
) => <String, dynamic>{
  'level': ?ReportOccupancyRequest._write_level(instance.level),
};
