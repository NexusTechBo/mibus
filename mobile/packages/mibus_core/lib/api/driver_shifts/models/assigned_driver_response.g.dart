// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'assigned_driver_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AssignedDriverResponse _$AssignedDriverResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'name',
      'licenseExpiresOn',
      'licenseExpiringSoon',
      'licenseExpired',
    ],
    disallowNullValues: const [
      'name',
      'licenseExpiresOn',
      'licenseExpiringSoon',
      'licenseExpired',
    ],
  );
  return AssignedDriverResponse(
    name: json['name'] as String,
    licenseExpiresOn: json['licenseExpiresOn'] as String,
    licenseExpiringSoon: json['licenseExpiringSoon'] as bool,
    licenseExpired: json['licenseExpired'] as bool,
    additionalProperties:
        AssignedDriverResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : AssignedDriverResponse._readExtras(
            AssignedDriverResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$AssignedDriverResponseToJson(
  AssignedDriverResponse instance,
) => <String, dynamic>{
  'name': instance.name,
  'licenseExpiresOn': instance.licenseExpiresOn,
  'licenseExpiringSoon': instance.licenseExpiringSoon,
  'licenseExpired': instance.licenseExpired,
};
