// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_tenant_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateTenantRequest _$UpdateTenantRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['name', 'status', 'version'],
    disallowNullValues: const ['name', 'status', 'version'],
  );
  return UpdateTenantRequest(
    name: json['name'] as String,
    status: UpdateTenantRequest._read_status(json['status']),
    version: UpdateTenantRequest._read_version(json['version']),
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
  'version': ?UpdateTenantRequest._write_version(instance.version),
};
