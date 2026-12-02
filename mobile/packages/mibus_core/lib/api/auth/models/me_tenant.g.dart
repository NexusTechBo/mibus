// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'me_tenant.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

MeTenant _$MeTenantFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'name', 'slug'],
    disallowNullValues: const ['id', 'name', 'slug'],
  );
  return MeTenant(
    id: json['id'] as String,
    name: json['name'] as String,
    slug: json['slug'] as String,
    additionalProperties: MeTenant._extras(json, 'additionalProperties') == null
        ? const {}
        : MeTenant._readExtras(MeTenant._extras(json, 'additionalProperties')),
  );
}

Map<String, dynamic> _$MeTenantToJson(MeTenant instance) => <String, dynamic>{
  'id': instance.id,
  'name': instance.name,
  'slug': instance.slug,
};
