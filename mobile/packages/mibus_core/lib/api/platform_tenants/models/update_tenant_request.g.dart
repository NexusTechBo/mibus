// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_tenant_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateTenantRequest _$UpdateTenantRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'status'],
    disallowNullValues: const ['name', 'status'],
  );
  return UpdateTenantRequest(
    name: json['name'] as String,
    status: UpdateTenantRequest._read_status(json['status']),
    additionalProperties:
        UpdateTenantRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateTenantRequest._readExtras(
            UpdateTenantRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateTenantRequestToJson(
  UpdateTenantRequest instance,
) => <String, dynamic>{
  'name': instance.name,
  'status': ?UpdateTenantRequest._write_status(instance.status),
};
