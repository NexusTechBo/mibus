// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_profile.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverProfile _$DriverProfileFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'fullName', 'tenant'],
    disallowNullValues: const ['id', 'fullName', 'tenant'],
  );
  return DriverProfile(
    id: json['id'] as String,
    fullName: json['fullName'] as String,
    tenant: DriverTenant.fromJson(json['tenant'] as Map<String, dynamic>),
    additionalProperties:
        DriverProfile._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverProfile._readExtras(
            DriverProfile._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverProfileToJson(DriverProfile instance) =>
    <String, dynamic>{
      'id': instance.id,
      'fullName': instance.fullName,
      'tenant': instance.tenant.toJson(),
    };
