// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'change_password_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ChangePasswordRequest _$ChangePasswordRequestFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['currentPassword', 'newPassword'],
    disallowNullValues: const ['currentPassword', 'newPassword'],
  );
  return ChangePasswordRequest(
    currentPassword: json['currentPassword'] as String,
    newPassword: json['newPassword'] as String,
    additionalProperties:
        ChangePasswordRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : ChangePasswordRequest._readExtras(
            ChangePasswordRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ChangePasswordRequestToJson(
  ChangePasswordRequest instance,
) => <String, dynamic>{
  'currentPassword': instance.currentPassword,
  'newPassword': instance.newPassword,
};
