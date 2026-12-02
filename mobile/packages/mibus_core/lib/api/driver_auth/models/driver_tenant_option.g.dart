// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_tenant_option.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverTenantOption _$DriverTenantOptionFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['slug', 'name'],
    disallowNullValues: const ['slug', 'name'],
  );
  return DriverTenantOption(
    slug: json['slug'] as String,
    name: json['name'] as String,
    additionalProperties:
        DriverTenantOption._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverTenantOption._readExtras(
            DriverTenantOption._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverTenantOptionToJson(DriverTenantOption instance) =>
    <String, dynamic>{'slug': instance.slug, 'name': instance.name};
