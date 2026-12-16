// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_user_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateUserRequest _$UpdateUserRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['fullName', 'role', 'status', 'version'],
    disallowNullValues: const ['fullName', 'role', 'status', 'version'],
  );
  return UpdateUserRequest(
    fullName: json['fullName'] as String,
    role: UpdateUserRequest._read_role(json['role']),
    status: UpdateUserRequest._read_status(json['status']),
    version: UpdateUserRequest._read_version(json['version']),
    additionalProperties:
        UpdateUserRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateUserRequest._readExtras(
            UpdateUserRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateUserRequestToJson(UpdateUserRequest instance) =>
    <String, dynamic>{
      'fullName': instance.fullName,
      'role': ?UpdateUserRequest._write_role(instance.role),
      'status': ?UpdateUserRequest._write_status(instance.status),
      'version': ?UpdateUserRequest._write_version(instance.version),
    };
