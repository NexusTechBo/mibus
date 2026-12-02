// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'mfa_setup_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MfaSetupResponse _$MfaSetupResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['secret', 'otpauthUri'],
    disallowNullValues: const ['secret', 'otpauthUri'],
  );
  return MfaSetupResponse(
    secret: json['secret'] as String,
    otpauthUri: json['otpauthUri'] as String,
    additionalProperties:
        MfaSetupResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : MfaSetupResponse._readExtras(
            MfaSetupResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$MfaSetupResponseToJson(MfaSetupResponse instance) =>
    <String, dynamic>{
      'secret': instance.secret,
      'otpauthUri': instance.otpauthUri,
    };
