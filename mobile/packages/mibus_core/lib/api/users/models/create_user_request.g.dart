// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_user_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateUserRequest _$CreateUserRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['email', 'fullName', 'role'],
    disallowNullValues: const ['email', 'fullName', 'role'],
  );
  return CreateUserRequest(
    email: json['email'] as String,
    fullName: json['fullName'] as String,
    role: CreateUserRequest._read_role(json['role']),
    additionalProperties:
        CreateUserRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateUserRequest._readExtras(
            CreateUserRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateUserRequestToJson(CreateUserRequest instance) =>
    <String, dynamic>{
      'email': instance.email,
      'fullName': instance.fullName,
      'role': ?CreateUserRequest._write_role(instance.role),
    };
