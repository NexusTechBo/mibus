// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'mfa_confirm_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MfaConfirmResponse _$MfaConfirmResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['recoveryCodes', 'me'],
    disallowNullValues: const ['recoveryCodes', 'me'],
  );
  return MfaConfirmResponse(
    recoveryCodes: (json['recoveryCodes'] as List<dynamic>)
        .map((e) => e as String)
        .toList(),
    me: MeResponse.fromJson(json['me'] as Map<String, dynamic>),
    additionalProperties:
        MfaConfirmResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : MfaConfirmResponse._readExtras(
            MfaConfirmResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$MfaConfirmResponseToJson(MfaConfirmResponse instance) =>
    <String, dynamic>{
      'recoveryCodes': instance.recoveryCodes,
      'me': instance.me.toJson(),
    };
