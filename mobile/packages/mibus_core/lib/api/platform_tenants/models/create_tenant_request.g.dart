// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_tenant_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateTenantRequest _$CreateTenantRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'slug', 'admin'],
    disallowNullValues: const ['name', 'slug', 'admin'],
  );
  return CreateTenantRequest(
    name: json['name'] as String,
    slug: json['slug'] as String,
    admin: TenantAdminRequest.fromJson(json['admin'] as Map<String, dynamic>),
    additionalProperties:
        CreateTenantRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateTenantRequest._readExtras(
            CreateTenantRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateTenantRequestToJson(
  CreateTenantRequest instance,
) => <String, dynamic>{
  'name': instance.name,
  'slug': instance.slug,
  'admin': instance.admin.toJson(),
};
