// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tenant_admin_summary.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TenantAdminSummary _$TenantAdminSummaryFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'email', 'fullName', 'status', 'mfaEnabled'],
    disallowNullValues: const [
      'id',
      'email',
      'fullName',
      'status',
      'mfaEnabled',
    ],
  );
  return TenantAdminSummary(
    id: json['id'] as String,
    email: json['email'] as String,
    fullName: json['fullName'] as String,
    status: TenantAdminSummary._read_status(json['status']),
    mfaEnabled: json['mfaEnabled'] as bool,
    additionalProperties:
        TenantAdminSummary._extras(json, 'additionalProperties') == null
        ? const {}
        : TenantAdminSummary._readExtras(
            TenantAdminSummary._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TenantAdminSummaryToJson(TenantAdminSummary instance) =>
    <String, dynamic>{
      'id': instance.id,
      'email': instance.email,
      'fullName': instance.fullName,
      'status': ?TenantAdminSummary._write_status(instance.status),
      'mfaEnabled': instance.mfaEnabled,
    };
