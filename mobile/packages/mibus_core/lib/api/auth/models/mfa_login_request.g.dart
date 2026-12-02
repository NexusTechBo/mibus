// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'mfa_login_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MfaLoginRequest _$MfaLoginRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['challengeToken'],
    disallowNullValues: const ['challengeToken'],
  );
  return MfaLoginRequest(
    challengeToken: json['challengeToken'] as String,
    code: json['code'] as String?,
    recoveryCode: json['recoveryCode'] as String?,
    additionalProperties:
        MfaLoginRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : MfaLoginRequest._readExtras(
            MfaLoginRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$MfaLoginRequestToJson(MfaLoginRequest instance) =>
    <String, dynamic>{
      'challengeToken': instance.challengeToken,
      'code': ?instance.code,
      'recoveryCode': ?instance.recoveryCode,
    };
