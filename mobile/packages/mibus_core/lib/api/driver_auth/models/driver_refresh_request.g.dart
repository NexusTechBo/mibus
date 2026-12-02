// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_refresh_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverRefreshRequest _$DriverRefreshRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['refreshToken', 'deviceId'],
    disallowNullValues: const ['refreshToken', 'deviceId'],
  );
  return DriverRefreshRequest(
    refreshToken: json['refreshToken'] as String,
    deviceId: json['deviceId'] as String,
    additionalProperties:
        DriverRefreshRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverRefreshRequest._readExtras(
            DriverRefreshRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverRefreshRequestToJson(
  DriverRefreshRequest instance,
) => <String, dynamic>{
  'refreshToken': instance.refreshToken,
  'deviceId': instance.deviceId,
};
