// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'refresh_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

RefreshResponse _$RefreshResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['sessionExpiresAt', 'sessionExpiresInSeconds'],
    disallowNullValues: const ['sessionExpiresAt', 'sessionExpiresInSeconds'],
  );
  return RefreshResponse(
    sessionExpiresAt: RefreshResponse._read_sessionExpiresAt(
      json['sessionExpiresAt'],
    ),
    sessionExpiresInSeconds: RefreshResponse._read_sessionExpiresInSeconds(
      json['sessionExpiresInSeconds'],
    ),
    additionalProperties:
        RefreshResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : RefreshResponse._readExtras(
            RefreshResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$RefreshResponseToJson(
  RefreshResponse instance,
) => <String, dynamic>{
  'sessionExpiresAt': ?RefreshResponse._write_sessionExpiresAt(
    instance.sessionExpiresAt,
  ),
  'sessionExpiresInSeconds': ?RefreshResponse._write_sessionExpiresInSeconds(
    instance.sessionExpiresInSeconds,
  ),
};
