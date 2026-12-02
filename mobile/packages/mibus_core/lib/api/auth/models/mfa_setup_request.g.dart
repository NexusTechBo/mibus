// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'mfa_setup_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MfaSetupRequest _$MfaSetupRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['challengeToken'],
    disallowNullValues: const ['challengeToken'],
  );
  return MfaSetupRequest(
    challengeToken: json['challengeToken'] as String,
    additionalProperties:
        MfaSetupRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : MfaSetupRequest._readExtras(
            MfaSetupRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$MfaSetupRequestToJson(MfaSetupRequest instance) =>
    <String, dynamic>{'challengeToken': instance.challengeToken};
