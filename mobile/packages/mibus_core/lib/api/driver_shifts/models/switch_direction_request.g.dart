// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'switch_direction_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SwitchDirectionRequest _$SwitchDirectionRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['direction'],
    disallowNullValues: const ['direction'],
  );
  return SwitchDirectionRequest(
    direction: SwitchDirectionRequest._read_direction(json['direction']),
    additionalProperties:
        SwitchDirectionRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : SwitchDirectionRequest._readExtras(
            SwitchDirectionRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$SwitchDirectionRequestToJson(
  SwitchDirectionRequest instance,
) => <String, dynamic>{
  'direction': ?SwitchDirectionRequest._write_direction(instance.direction),
};
