// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'initial_password_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

InitialPasswordRequest _$InitialPasswordRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['challengeToken', 'newPassword'],
    disallowNullValues: const ['challengeToken', 'newPassword'],
  );
  return InitialPasswordRequest(
    challengeToken: json['challengeToken'] as String,
    newPassword: json['newPassword'] as String,
    additionalProperties:
        InitialPasswordRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : InitialPasswordRequest._readExtras(
            InitialPasswordRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$InitialPasswordRequestToJson(
  InitialPasswordRequest instance,
) => <String, dynamic>{
  'challengeToken': instance.challengeToken,
  'newPassword': instance.newPassword,
};
