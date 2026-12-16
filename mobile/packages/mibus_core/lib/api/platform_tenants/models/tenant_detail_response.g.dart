// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tenant_detail_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TenantDetailResponse _$TenantDetailResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'name',
      'slug',
      'status',
      'admins',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'name',
      'slug',
      'status',
      'admins',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return TenantDetailResponse(
    id: json['id'] as String,
    name: json['name'] as String,
    slug: json['slug'] as String,
    status: TenantDetailResponse._read_status(json['status']),
    admins: (json['admins'] as List<dynamic>)
        .map((e) => TenantAdminSummary.fromJson(e as Map<String, dynamic>))
        .toList(),
    createdAt: TenantDetailResponse._read_createdAt(json['createdAt']),
    updatedAt: TenantDetailResponse._read_updatedAt(json['updatedAt']),
    version: TenantDetailResponse._read_version(json['version']),
    additionalProperties:
        TenantDetailResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : TenantDetailResponse._readExtras(
            TenantDetailResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TenantDetailResponseToJson(
  TenantDetailResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'name': instance.name,
  'slug': instance.slug,
  'status': ?TenantDetailResponse._write_status(instance.status),
  'admins': instance.admins.map((e) => e.toJson()).toList(),
  'createdAt': ?TenantDetailResponse._write_createdAt(instance.createdAt),
  'updatedAt': ?TenantDetailResponse._write_updatedAt(instance.updatedAt),
  'version': ?TenantDetailResponse._write_version(instance.version),
};
