// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_fare_table_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicFareTableResponse _$PublicFareTableResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['version', 'effectiveFrom', 'categories', 'segments'],
    disallowNullValues: const [
      'version',
      'effectiveFrom',
      'categories',
      'segments',
    ],
  );
  return PublicFareTableResponse(
    version: PublicFareTableResponse._read_version(json['version']),
    effectiveFrom: PublicFareTableResponse._read_effectiveFrom(
      json['effectiveFrom'],
    ),
    categories: (json['categories'] as List<dynamic>)
        .map(
          (e) => PublicFareCategoryResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    segments: (json['segments'] as List<dynamic>)
        .map(
          (e) => PublicFareSegmentResponse.fromJson(e as Map<String, dynamic>),
        )
        .toList(),
    additionalProperties:
        PublicFareTableResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicFareTableResponse._readExtras(
            PublicFareTableResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicFareTableResponseToJson(
  PublicFareTableResponse instance,
) => <String, dynamic>{
  'version': ?PublicFareTableResponse._write_version(instance.version),
  'effectiveFrom': ?PublicFareTableResponse._write_effectiveFrom(
    instance.effectiveFrom,
  ),
  'categories': instance.categories.map((e) => e.toJson()).toList(),
  'segments': instance.segments.map((e) => e.toJson()).toList(),
};
