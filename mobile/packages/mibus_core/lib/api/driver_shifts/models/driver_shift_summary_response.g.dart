// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_shift_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverShiftSummaryResponse _$DriverShiftSummaryResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'status',
      'bus',
      'line',
      'startedAt',
      'endedAt',
      'tripCount',
      'durationMinutes',
      'distanceKm',
    ],
    disallowNullValues: const [
      'id',
      'status',
      'bus',
      'line',
      'startedAt',
      'tripCount',
      'durationMinutes',
    ],
  );
  return DriverShiftSummaryResponse(
    id: json['id'] as String,
    status: DriverShiftSummaryResponse._read_status(json['status']),
    bus: ShiftBusResponse.fromJson(json['bus'] as Map<String, dynamic>),
    line: ShiftLineResponse.fromJson(json['line'] as Map<String, dynamic>),
    startedAt: DriverShiftSummaryResponse._read_startedAt(json['startedAt']),
    endedAt: DriverShiftSummaryResponse._read_endedAt(json['endedAt']),
    tripCount: DriverShiftSummaryResponse._read_tripCount(json['tripCount']),
    durationMinutes: DriverShiftSummaryResponse._read_durationMinutes(
      json['durationMinutes'],
    ),
    distanceKm: json['distanceKm'] as num?,
    additionalProperties:
        DriverShiftSummaryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverShiftSummaryResponse._readExtras(
            DriverShiftSummaryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverShiftSummaryResponseToJson(
  DriverShiftSummaryResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'status': ?DriverShiftSummaryResponse._write_status(instance.status),
  'bus': instance.bus.toJson(),
  'line': instance.line.toJson(),
  'startedAt': ?DriverShiftSummaryResponse._write_startedAt(instance.startedAt),
  'endedAt': DriverShiftSummaryResponse._write_endedAt(instance.endedAt),
  'tripCount': ?DriverShiftSummaryResponse._write_tripCount(instance.tripCount),
  'durationMinutes': ?DriverShiftSummaryResponse._write_durationMinutes(
    instance.durationMinutes,
  ),
  'distanceKm': instance.distanceKm,
};
