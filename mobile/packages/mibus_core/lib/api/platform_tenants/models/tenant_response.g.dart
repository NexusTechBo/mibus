// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'tenant_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

TenantResponse _$TenantResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'name',
      'slug',
      'status',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'name',
      'slug',
      'status',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return TenantResponse(
    id: json['id'] as String,
    name: json['name'] as String,
    slug: json['slug'] as String,
    status: TenantResponse._read_status(json['status']),
    createdAt: TenantResponse._read_createdAt(json['createdAt']),
    updatedAt: TenantResponse._read_updatedAt(json['updatedAt']),
    version: TenantResponse._read_version(json['version']),
    additionalProperties:
        TenantResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : TenantResponse._readExtras(
            TenantResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$TenantResponseToJson(TenantResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'name': instance.name,
      'slug': instance.slug,
      'status': ?TenantResponse._write_status(instance.status),
      'createdAt': ?TenantResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?TenantResponse._write_updatedAt(instance.updatedAt),
      'version': ?TenantResponse._write_version(instance.version),
    };
