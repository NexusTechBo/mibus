// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'start_shift_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

StartShiftRequest _$StartShiftRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['driverId', 'busId', 'direction'],
    disallowNullValues: const ['driverId', 'busId', 'direction'],
  );
  return StartShiftRequest(
    driverId: json['driverId'] as String,
    busId: json['busId'] as String,
    direction: StartShiftRequest._read_direction(json['direction']),
    additionalProperties:
        StartShiftRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : StartShiftRequest._readExtras(
            StartShiftRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$StartShiftRequestToJson(StartShiftRequest instance) =>
    <String, dynamic>{
      'driverId': instance.driverId,
      'busId': instance.busId,
      'direction': ?StartShiftRequest._write_direction(instance.direction),
    };
