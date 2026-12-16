// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'user_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UserResponse _$UserResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'email',
      'fullName',
      'role',
      'status',
      'mfaEnabled',
      'mustChangePassword',
      'lastLoginAt',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'email',
      'fullName',
      'role',
      'status',
      'mfaEnabled',
      'mustChangePassword',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return UserResponse(
    id: json['id'] as String,
    email: json['email'] as String,
    fullName: json['fullName'] as String,
    role: UserResponse._read_role(json['role']),
    status: UserResponse._read_status(json['status']),
    mfaEnabled: json['mfaEnabled'] as bool,
    mustChangePassword: json['mustChangePassword'] as bool,
    lastLoginAt: UserResponse._read_lastLoginAt(json['lastLoginAt']),
    createdAt: UserResponse._read_createdAt(json['createdAt']),
    updatedAt: UserResponse._read_updatedAt(json['updatedAt']),
    version: UserResponse._read_version(json['version']),
    additionalProperties:
        UserResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : UserResponse._readExtras(
            UserResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UserResponseToJson(UserResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'email': instance.email,
      'fullName': instance.fullName,
      'role': ?UserResponse._write_role(instance.role),
      'status': ?UserResponse._write_status(instance.status),
      'mfaEnabled': instance.mfaEnabled,
      'mustChangePassword': instance.mustChangePassword,
      'lastLoginAt': UserResponse._write_lastLoginAt(instance.lastLoginAt),
      'createdAt': ?UserResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?UserResponse._write_updatedAt(instance.updatedAt),
      'version': ?UserResponse._write_version(instance.version),
    };
