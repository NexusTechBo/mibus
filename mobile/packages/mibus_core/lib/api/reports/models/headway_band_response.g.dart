// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'headway_band_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

HeadwayBandResponse _$HeadwayBandResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['key', 'label', 'fromLocal', 'toLocal'],
    disallowNullValues: const ['key', 'label', 'fromLocal', 'toLocal'],
  );
  return HeadwayBandResponse(
    key: json['key'] as String,
    label: json['label'] as String,
    fromLocal: json['fromLocal'] as String,
    toLocal: json['toLocal'] as String,
    additionalProperties:
        HeadwayBandResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : HeadwayBandResponse._readExtras(
            HeadwayBandResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$HeadwayBandResponseToJson(
  HeadwayBandResponse instance,
) => <String, dynamic>{
  'key': instance.key,
  'label': instance.label,
  'fromLocal': instance.fromLocal,
  'toLocal': instance.toLocal,
};
