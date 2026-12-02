// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_login_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverLoginRequest _$DriverLoginRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['ci', 'pin', 'deviceId'],
    disallowNullValues: const ['ci', 'pin', 'deviceId'],
  );
  return DriverLoginRequest(
    ci: json['ci'] as String,
    pin: json['pin'] as String,
    deviceId: json['deviceId'] as String,
    deviceModel: json['deviceModel'] as String?,
    tenantSlug: json['tenantSlug'] as String?,
    additionalProperties:
        DriverLoginRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverLoginRequest._readExtras(
            DriverLoginRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverLoginRequestToJson(DriverLoginRequest instance) =>
    <String, dynamic>{
      'ci': instance.ci,
      'pin': instance.pin,
      'deviceId': instance.deviceId,
      'deviceModel': ?instance.deviceModel,
      'tenantSlug': ?instance.tenantSlug,
    };
