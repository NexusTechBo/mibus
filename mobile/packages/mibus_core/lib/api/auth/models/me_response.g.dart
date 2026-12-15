// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'me_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MeResponse _$MeResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'email',
      'fullName',
      'role',
      'tenant',
      'sessionExpiresAt',
      'sessionExpiresInSeconds',
    ],
    disallowNullValues: const [
      'id',
      'email',
      'fullName',
      'role',
      'sessionExpiresAt',
      'sessionExpiresInSeconds',
    ],
  );
  return MeResponse(
    id: json['id'] as String,
    email: json['email'] as String,
    fullName: json['fullName'] as String,
    role: MeResponse._read_role(json['role']),
    tenant: json['tenant'] == null
        ? null
        : MeTenant.fromJson(json['tenant'] as Map<String, dynamic>),
    sessionExpiresAt: MeResponse._read_sessionExpiresAt(
      json['sessionExpiresAt'],
    ),
    sessionExpiresInSeconds: MeResponse._read_sessionExpiresInSeconds(
      json['sessionExpiresInSeconds'],
    ),
    additionalProperties:
        MeResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : MeResponse._readExtras(
            MeResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$MeResponseToJson(MeResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'email': instance.email,
      'fullName': instance.fullName,
      'role': ?MeResponse._write_role(instance.role),
      'tenant': instance.tenant?.toJson(),
      'sessionExpiresAt': ?MeResponse._write_sessionExpiresAt(
        instance.sessionExpiresAt,
      ),
      'sessionExpiresInSeconds': ?MeResponse._write_sessionExpiresInSeconds(
        instance.sessionExpiresInSeconds,
      ),
    };
