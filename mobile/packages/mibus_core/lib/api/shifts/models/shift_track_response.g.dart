// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_track_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftTrackResponse _$ShiftTrackResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'shiftId',
      'tripId',
      'from',
      'to',
      'pointCount',
      'geometry',
    ],
    disallowNullValues: const ['shiftId', 'from', 'to', 'pointCount'],
  );
  return ShiftTrackResponse(
    shiftId: json['shiftId'] as String,
    tripId: json['tripId'] as String?,
    from: ShiftTrackResponse._read_from(json['from']),
    to: ShiftTrackResponse._read_to(json['to']),
    pointCount: ShiftTrackResponse._read_pointCount(json['pointCount']),
    geometry: json['geometry'] == null
        ? null
        : LineStringGeometry.fromJson(json['geometry'] as Map<String, dynamic>),
    additionalProperties:
        ShiftTrackResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftTrackResponse._readExtras(
            ShiftTrackResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftTrackResponseToJson(ShiftTrackResponse instance) =>
    <String, dynamic>{
      'shiftId': instance.shiftId,
      'tripId': instance.tripId,
      'from': ?ShiftTrackResponse._write_from(instance.from),
      'to': ?ShiftTrackResponse._write_to(instance.to),
      'pointCount': ?ShiftTrackResponse._write_pointCount(instance.pointCount),
      'geometry': instance.geometry?.toJson(),
    };
