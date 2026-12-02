// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_tenant.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverTenant _$DriverTenantFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'name'],
    disallowNullValues: const ['id', 'name'],
  );
  return DriverTenant(
    id: json['id'] as String,
    name: json['name'] as String,
    additionalProperties:
        DriverTenant._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverTenant._readExtras(
            DriverTenant._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverTenantToJson(DriverTenant instance) =>
    <String, dynamic>{'id': instance.id, 'name': instance.name};
