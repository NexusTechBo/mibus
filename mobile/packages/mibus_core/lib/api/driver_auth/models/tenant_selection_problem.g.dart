// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tenant_selection_problem.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TenantSelectionProblem _$TenantSelectionProblemFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['type', 'title', 'status', 'detail', 'tenants'],
    disallowNullValues: const ['type', 'title', 'status', 'tenants'],
  );
  return TenantSelectionProblem(
    type: json['type'] as String,
    title: json['title'] as String,
    status: TenantSelectionProblem._read_status(json['status']),
    detail: json['detail'] as String?,
    tenants: (json['tenants'] as List<dynamic>)
        .map((e) => DriverTenantOption.fromJson(e as Map<String, dynamic>))
        .toList(),
    additionalProperties:
        TenantSelectionProblem._extras(json, 'additionalProperties') == null
        ? const {}
        : TenantSelectionProblem._readExtras(
            TenantSelectionProblem._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TenantSelectionProblemToJson(
  TenantSelectionProblem instance,
) => <String, dynamic>{
  'type': instance.type,
  'title': instance.title,
  'status': ?TenantSelectionProblem._write_status(instance.status),
  'detail': instance.detail,
  'tenants': instance.tenants.map((e) => e.toJson()).toList(),
};
