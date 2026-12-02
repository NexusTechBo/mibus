// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_logout_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverLogoutRequest _$DriverLogoutRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['refreshToken'],
    disallowNullValues: const ['refreshToken'],
  );
  return DriverLogoutRequest(
    refreshToken: json['refreshToken'] as String,
    additionalProperties:
        DriverLogoutRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverLogoutRequest._readExtras(
            DriverLogoutRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverLogoutRequestToJson(
  DriverLogoutRequest instance,
) => <String, dynamic>{'refreshToken': instance.refreshToken};
