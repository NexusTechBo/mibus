// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'owner_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

OwnerResponse _$OwnerResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'fullName',
      'ci',
      'phone',
      'busCount',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'fullName',
      'busCount',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return OwnerResponse(
    id: json['id'] as String,
    fullName: json['fullName'] as String,
    ci: json['ci'] as String?,
    phone: json['phone'] as String?,
    busCount: OwnerResponse._read_busCount(json['busCount']),
    createdAt: OwnerResponse._read_createdAt(json['createdAt']),
    updatedAt: OwnerResponse._read_updatedAt(json['updatedAt']),
    version: OwnerResponse._read_version(json['version']),
    additionalProperties:
        OwnerResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : OwnerResponse._readExtras(
            OwnerResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$OwnerResponseToJson(OwnerResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'fullName': instance.fullName,
      'ci': instance.ci,
      'phone': instance.phone,
      'busCount': ?OwnerResponse._write_busCount(instance.busCount),
      'createdAt': ?OwnerResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?OwnerResponse._write_updatedAt(instance.updatedAt),
      'version': ?OwnerResponse._write_version(instance.version),
    };
