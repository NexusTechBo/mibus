// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'login_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

LoginResponse _$LoginResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['status', 'challengeToken', 'me'],
    disallowNullValues: const ['status'],
  );
  return LoginResponse(
    status: LoginResponse._read_status(json['status']),
    challengeToken: json['challengeToken'] as String?,
    me: json['me'] == null
        ? null
        : MeResponse.fromJson(json['me'] as Map<String, dynamic>),
    additionalProperties:
        LoginResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : LoginResponse._readExtras(
            LoginResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$LoginResponseToJson(LoginResponse instance) =>
    <String, dynamic>{
      'status': ?LoginResponse._write_status(instance.status),
      'challengeToken': instance.challengeToken,
      'me': instance.me?.toJson(),
    };
