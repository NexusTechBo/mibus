// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tenant_admin_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TenantAdminRequest _$TenantAdminRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['email', 'fullName'],
    disallowNullValues: const ['email', 'fullName'],
  );
  return TenantAdminRequest(
    email: json['email'] as String,
    fullName: json['fullName'] as String,
    additionalProperties:
        TenantAdminRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : TenantAdminRequest._readExtras(
            TenantAdminRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TenantAdminRequestToJson(TenantAdminRequest instance) =>
    <String, dynamic>{'email': instance.email, 'fullName': instance.fullName};
