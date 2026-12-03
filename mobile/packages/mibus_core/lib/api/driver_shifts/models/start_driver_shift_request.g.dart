// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'start_driver_shift_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

StartDriverShiftRequest _$StartDriverShiftRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['busId', 'direction'],
    disallowNullValues: const ['busId', 'direction', 'takeover'],
  );
  return StartDriverShiftRequest(
    busId: json['busId'] as String,
    direction: StartDriverShiftRequest._read_direction(json['direction']),
    takeover: StartDriverShiftRequest._presentValue(json, 'takeover') == null
        ? false
        : StartDriverShiftRequest._read_takeover(
            StartDriverShiftRequest._presentValue(json, 'takeover') as Object,
          ),
    additionalProperties:
        StartDriverShiftRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : StartDriverShiftRequest._readExtras(
            StartDriverShiftRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$StartDriverShiftRequestToJson(
  StartDriverShiftRequest instance,
) => <String, dynamic>{
  'busId': instance.busId,
  'direction': ?StartDriverShiftRequest._write_direction(instance.direction),
  'takeover': ?StartDriverShiftRequest._write_takeover(instance.takeover),
};
