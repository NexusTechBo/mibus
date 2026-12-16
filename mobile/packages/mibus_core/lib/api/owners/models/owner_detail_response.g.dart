// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'owner_detail_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

OwnerDetailResponse _$OwnerDetailResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'fullName',
      'ci',
      'phone',
      'buses',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'fullName',
      'buses',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return OwnerDetailResponse(
    id: json['id'] as String,
    fullName: json['fullName'] as String,
    ci: json['ci'] as String?,
    phone: json['phone'] as String?,
    buses: (json['buses'] as List<dynamic>)
        .map((e) => OwnerBusSummary.fromJson(e as Map<String, dynamic>))
        .toList(),
    createdAt: OwnerDetailResponse._read_createdAt(json['createdAt']),
    updatedAt: OwnerDetailResponse._read_updatedAt(json['updatedAt']),
    version: OwnerDetailResponse._read_version(json['version']),
    additionalProperties:
        OwnerDetailResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : OwnerDetailResponse._readExtras(
            OwnerDetailResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$OwnerDetailResponseToJson(
  OwnerDetailResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'fullName': instance.fullName,
  'ci': instance.ci,
  'phone': instance.phone,
  'buses': instance.buses.map((e) => e.toJson()).toList(),
  'createdAt': ?OwnerDetailResponse._write_createdAt(instance.createdAt),
  'updatedAt': ?OwnerDetailResponse._write_updatedAt(instance.updatedAt),
  'version': ?OwnerDetailResponse._write_version(instance.version),
};
