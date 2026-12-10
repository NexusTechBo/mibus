// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_line_direction_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicLineDirectionResponse _$PublicLineDirectionResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['direction', 'distanceM', 'toName'],
    disallowNullValues: const ['direction'],
  );
  return PublicLineDirectionResponse(
    direction: PublicLineDirectionResponse._read_direction(json['direction']),
    distanceM: PublicLineDirectionResponse._read_distanceM(json['distanceM']),
    toName: json['toName'] as String?,
    additionalProperties:
        PublicLineDirectionResponse._extras(json, 'additionalProperties') ==
            null
        ? const {}
        : PublicLineDirectionResponse._readExtras(
            PublicLineDirectionResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicLineDirectionResponseToJson(
  PublicLineDirectionResponse instance,
) => <String, dynamic>{
  'direction': ?PublicLineDirectionResponse._write_direction(
    instance.direction,
  ),
  'distanceM': PublicLineDirectionResponse._write_distanceM(instance.distanceM),
  'toName': instance.toName,
};
