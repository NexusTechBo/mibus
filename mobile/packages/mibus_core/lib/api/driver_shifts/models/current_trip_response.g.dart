// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'current_trip_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CurrentTripResponse _$CurrentTripResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'sequence', 'direction', 'routeId', 'startedAt'],
    disallowNullValues: const [
      'id',
      'sequence',
      'direction',
      'routeId',
      'startedAt',
    ],
  );
  return CurrentTripResponse(
    id: json['id'] as String,
    sequence: CurrentTripResponse._read_sequence(json['sequence']),
    direction: CurrentTripResponse._read_direction(json['direction']),
    routeId: json['routeId'] as String,
    startedAt: CurrentTripResponse._read_startedAt(json['startedAt']),
    additionalProperties:
        CurrentTripResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : CurrentTripResponse._readExtras(
            CurrentTripResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CurrentTripResponseToJson(
  CurrentTripResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'sequence': ?CurrentTripResponse._write_sequence(instance.sequence),
  'direction': ?CurrentTripResponse._write_direction(instance.direction),
  'routeId': instance.routeId,
  'startedAt': ?CurrentTripResponse._write_startedAt(instance.startedAt),
};
