// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_session_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverSessionResponse _$DriverSessionResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'accessToken',
      'accessTokenExpiresAt',
      'refreshToken',
      'refreshTokenExpiresAt',
      'driver',
    ],
    disallowNullValues: const [
      'accessToken',
      'accessTokenExpiresAt',
      'refreshToken',
      'refreshTokenExpiresAt',
      'driver',
    ],
  );
  return DriverSessionResponse(
    accessToken: json['accessToken'] as String,
    accessTokenExpiresAt: DriverSessionResponse._read_accessTokenExpiresAt(
      json['accessTokenExpiresAt'],
    ),
    refreshToken: json['refreshToken'] as String,
    refreshTokenExpiresAt: DriverSessionResponse._read_refreshTokenExpiresAt(
      json['refreshTokenExpiresAt'],
    ),
    driver: DriverProfile.fromJson(json['driver'] as Map<String, dynamic>),
    additionalProperties:
        DriverSessionResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverSessionResponse._readExtras(
            DriverSessionResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverSessionResponseToJson(
  DriverSessionResponse instance,
) => <String, dynamic>{
  'accessToken': instance.accessToken,
  'accessTokenExpiresAt': ?DriverSessionResponse._write_accessTokenExpiresAt(
    instance.accessTokenExpiresAt,
  ),
  'refreshToken': instance.refreshToken,
  'refreshTokenExpiresAt': ?DriverSessionResponse._write_refreshTokenExpiresAt(
    instance.refreshTokenExpiresAt,
  ),
  'driver': instance.driver.toJson(),
};
