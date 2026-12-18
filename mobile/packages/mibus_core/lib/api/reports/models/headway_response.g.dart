// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'headway_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

HeadwayResponse _$HeadwayResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'lineId',
      'lineCode',
      'direction',
      'band',
      'medianMinutes',
      'samples',
    ],
    disallowNullValues: const [
      'lineId',
      'lineCode',
      'direction',
      'band',
      'medianMinutes',
      'samples',
    ],
  );
  return HeadwayResponse(
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    direction: HeadwayResponse._read_direction(json['direction']),
    band: HeadwayBandResponse.fromJson(json['band'] as Map<String, dynamic>),
    medianMinutes: json['medianMinutes'] as num,
    samples: HeadwayResponse._read_samples(json['samples']),
    additionalProperties:
        HeadwayResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : HeadwayResponse._readExtras(
            HeadwayResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$HeadwayResponseToJson(HeadwayResponse instance) =>
    <String, dynamic>{
      'lineId': instance.lineId,
      'lineCode': instance.lineCode,
      'direction': ?HeadwayResponse._write_direction(instance.direction),
      'band': instance.band.toJson(),
      'medianMinutes': instance.medianMinutes,
      'samples': ?HeadwayResponse._write_samples(instance.samples),
    };
