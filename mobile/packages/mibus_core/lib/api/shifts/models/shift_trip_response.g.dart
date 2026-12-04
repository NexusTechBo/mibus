// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_trip_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftTripResponse _$ShiftTripResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'sequence',
      'direction',
      'routeId',
      'startedAt',
      'endedAt',
      'distanceM',
    ],
    disallowNullValues: const [
      'id',
      'sequence',
      'direction',
      'routeId',
      'startedAt',
    ],
  );
  return ShiftTripResponse(
    id: json['id'] as String,
    sequence: ShiftTripResponse._read_sequence(json['sequence']),
    direction: ShiftTripResponse._read_direction(json['direction']),
    routeId: json['routeId'] as String,
    startedAt: ShiftTripResponse._read_startedAt(json['startedAt']),
    endedAt: ShiftTripResponse._read_endedAt(json['endedAt']),
    distanceM: ShiftTripResponse._read_distanceM(json['distanceM']),
    additionalProperties:
        ShiftTripResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftTripResponse._readExtras(
            ShiftTripResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftTripResponseToJson(ShiftTripResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'sequence': ?ShiftTripResponse._write_sequence(instance.sequence),
      'direction': ?ShiftTripResponse._write_direction(instance.direction),
      'routeId': instance.routeId,
      'startedAt': ?ShiftTripResponse._write_startedAt(instance.startedAt),
      'endedAt': ShiftTripResponse._write_endedAt(instance.endedAt),
      'distanceM': ShiftTripResponse._write_distanceM(instance.distanceM),
    };
