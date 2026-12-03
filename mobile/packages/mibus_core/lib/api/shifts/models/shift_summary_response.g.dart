// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_summary_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftSummaryResponse _$ShiftSummaryResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'status',
      'bus',
      'line',
      'driver',
      'startedAt',
      'endedAt',
      'currentDirection',
      'tripCount',
    ],
    disallowNullValues: const [
      'id',
      'status',
      'bus',
      'line',
      'driver',
      'startedAt',
      'tripCount',
    ],
  );
  return ShiftSummaryResponse(
    id: json['id'] as String,
    status: ShiftSummaryResponse._read_status(json['status']),
    bus: ShiftBusResponse.fromJson(json['bus'] as Map<String, dynamic>),
    line: ShiftLineResponse.fromJson(json['line'] as Map<String, dynamic>),
    driver: ShiftDriverResponse.fromJson(
      json['driver'] as Map<String, dynamic>,
    ),
    startedAt: ShiftSummaryResponse._read_startedAt(json['startedAt']),
    endedAt: ShiftSummaryResponse._read_endedAt(json['endedAt']),
    currentDirection: ShiftSummaryResponse._read_currentDirection(
      json['currentDirection'],
    ),
    tripCount: ShiftSummaryResponse._read_tripCount(json['tripCount']),
    additionalProperties:
        ShiftSummaryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftSummaryResponse._readExtras(
            ShiftSummaryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftSummaryResponseToJson(
  ShiftSummaryResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'status': ?ShiftSummaryResponse._write_status(instance.status),
  'bus': instance.bus.toJson(),
  'line': instance.line.toJson(),
  'driver': instance.driver.toJson(),
  'startedAt': ?ShiftSummaryResponse._write_startedAt(instance.startedAt),
  'endedAt': ShiftSummaryResponse._write_endedAt(instance.endedAt),
  'currentDirection': ShiftSummaryResponse._write_currentDirection(
    instance.currentDirection,
  ),
  'tripCount': ?ShiftSummaryResponse._write_tripCount(instance.tripCount),
};
