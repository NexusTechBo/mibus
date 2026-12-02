// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'mfa_confirm_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MfaConfirmRequest _$MfaConfirmRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['challengeToken', 'code'],
    disallowNullValues: const ['challengeToken', 'code'],
  );
  return MfaConfirmRequest(
    challengeToken: json['challengeToken'] as String,
    code: json['code'] as String,
    additionalProperties:
        MfaConfirmRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : MfaConfirmRequest._readExtras(
            MfaConfirmRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$MfaConfirmRequestToJson(MfaConfirmRequest instance) =>
    <String, dynamic>{
      'challengeToken': instance.challengeToken,
      'code': instance.code,
    };
