// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_user_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateUserResponse _$CreateUserResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['user', 'temporaryPassword'],
    disallowNullValues: const ['user', 'temporaryPassword'],
  );
  return CreateUserResponse(
    user: UserResponse.fromJson(json['user'] as Map<String, dynamic>),
    temporaryPassword: json['temporaryPassword'] as String,
    additionalProperties:
        CreateUserResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateUserResponse._readExtras(
            CreateUserResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateUserResponseToJson(CreateUserResponse instance) =>
    <String, dynamic>{
      'user': instance.user.toJson(),
      'temporaryPassword': instance.temporaryPassword,
    };
