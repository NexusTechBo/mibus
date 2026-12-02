// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_tenant_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateTenantResponse _$CreateTenantResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['tenant', 'admin', 'adminTemporaryPassword'],
    disallowNullValues: const ['tenant', 'admin', 'adminTemporaryPassword'],
  );
  return CreateTenantResponse(
    tenant: TenantResponse.fromJson(json['tenant'] as Map<String, dynamic>),
    admin: UserResponse.fromJson(json['admin'] as Map<String, dynamic>),
    adminTemporaryPassword: json['adminTemporaryPassword'] as String,
    additionalProperties:
        CreateTenantResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateTenantResponse._readExtras(
            CreateTenantResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateTenantResponseToJson(
  CreateTenantResponse instance,
) => <String, dynamic>{
  'tenant': instance.tenant.toJson(),
  'admin': instance.admin.toJson(),
  'adminTemporaryPassword': instance.adminTemporaryPassword,
};
