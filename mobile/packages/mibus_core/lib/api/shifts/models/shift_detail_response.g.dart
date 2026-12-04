// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_detail_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftDetailResponse _$ShiftDetailResponseFromJson(Map<String, dynamic> json) {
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
      'startedByUserId',
      'closedByUserId',
      'closeNote',
      'trips',
    ],
    disallowNullValues: const [
      'id',
      'status',
      'bus',
      'line',
      'driver',
      'startedAt',
      'trips',
    ],
  );
  return ShiftDetailResponse(
    id: json['id'] as String,
    status: ShiftDetailResponse._read_status(json['status']),
    bus: ShiftBusResponse.fromJson(json['bus'] as Map<String, dynamic>),
    line: ShiftLineResponse.fromJson(json['line'] as Map<String, dynamic>),
    driver: ShiftDriverResponse.fromJson(
      json['driver'] as Map<String, dynamic>,
    ),
    startedAt: ShiftDetailResponse._read_startedAt(json['startedAt']),
    endedAt: ShiftDetailResponse._read_endedAt(json['endedAt']),
    startedByUserId: json['startedByUserId'] as String?,
    closedByUserId: json['closedByUserId'] as String?,
    closeNote: json['closeNote'] as String?,
    trips: (json['trips'] as List<dynamic>)
        .map((e) => ShiftTripResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        ShiftDetailResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftDetailResponse._readExtras(
            ShiftDetailResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftDetailResponseToJson(
  ShiftDetailResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'status': ?ShiftDetailResponse._write_status(instance.status),
  'bus': instance.bus.toJson(),
  'line': instance.line.toJson(),
  'driver': instance.driver.toJson(),
  'startedAt': ?ShiftDetailResponse._write_startedAt(instance.startedAt),
  'endedAt': ShiftDetailResponse._write_endedAt(instance.endedAt),
  'startedByUserId': instance.startedByUserId,
  'closedByUserId': instance.closedByUserId,
  'closeNote': instance.closeNote,
  'trips': instance.trips.map((e) => e.toJson()).toList(),
};
