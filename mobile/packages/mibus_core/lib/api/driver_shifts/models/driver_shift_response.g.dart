// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_shift_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverShiftResponse _$DriverShiftResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'status',
      'bus',
      'line',
      'startedAt',
      'endedAt',
      'currentTrip',
      'tripCount',
      'occupancy',
      'routeEnds',
    ],
    disallowNullValues: const [
      'id',
      'status',
      'bus',
      'line',
      'startedAt',
      'tripCount',
      'routeEnds',
    ],
  );
  return DriverShiftResponse(
    id: json['id'] as String,
    status: DriverShiftResponse._read_status(json['status']),
    bus: ShiftBusResponse.fromJson(json['bus'] as Map<String, dynamic>),
    line: ShiftLineResponse.fromJson(json['line'] as Map<String, dynamic>),
    startedAt: DriverShiftResponse._read_startedAt(json['startedAt']),
    endedAt: DriverShiftResponse._read_endedAt(json['endedAt']),
    currentTrip: json['currentTrip'] == null
        ? null
        : CurrentTripResponse.fromJson(
            json['currentTrip'] as Map<String, dynamic>,
          ),
    tripCount: DriverShiftResponse._read_tripCount(json['tripCount']),
    occupancy: json['occupancy'] == null
        ? null
        : ShiftOccupancyResponse.fromJson(
            json['occupancy'] as Map<String, dynamic>,
          ),
    routeEnds: (json['routeEnds'] as List<dynamic>)
        .map((e) => RouteEndResponse.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        DriverShiftResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverShiftResponse._readExtras(
            DriverShiftResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverShiftResponseToJson(
  DriverShiftResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'status': ?DriverShiftResponse._write_status(instance.status),
  'bus': instance.bus.toJson(),
  'line': instance.line.toJson(),
  'startedAt': ?DriverShiftResponse._write_startedAt(instance.startedAt),
  'endedAt': DriverShiftResponse._write_endedAt(instance.endedAt),
  'currentTrip': instance.currentTrip?.toJson(),
  'tripCount': ?DriverShiftResponse._write_tripCount(instance.tripCount),
  'occupancy': instance.occupancy?.toJson(),
  'routeEnds': instance.routeEnds.map((e) => e.toJson()).toList(),
};
