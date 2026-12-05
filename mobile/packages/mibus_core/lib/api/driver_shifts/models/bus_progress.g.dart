// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_progress.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusProgress _$BusProgressFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['tripId', 'progressM', 'routeLengthM', 'recordedAt'],
    disallowNullValues: const [
      'tripId',
      'progressM',
      'routeLengthM',
      'recordedAt',
    ],
  );
  return BusProgress(
    tripId: json['tripId'] as String,
    progressM: BusProgress._read_progressM(json['progressM']),
    routeLengthM: BusProgress._read_routeLengthM(json['routeLengthM']),
    recordedAt: BusProgress._read_recordedAt(json['recordedAt']),
    additionalProperties:
        BusProgress._extras(json, 'additionalProperties') == null
        ? const {}
        : BusProgress._readExtras(
            BusProgress._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusProgressToJson(BusProgress instance) =>
    <String, dynamic>{
      'tripId': instance.tripId,
      'progressM': ?BusProgress._write_progressM(instance.progressM),
      'routeLengthM': ?BusProgress._write_routeLengthM(instance.routeLengthM),
      'recordedAt': ?BusProgress._write_recordedAt(instance.recordedAt),
    };
