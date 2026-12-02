// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'public_zone_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

PublicZoneResponse _$PublicZoneResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['id', 'name'],
    disallowNullValues: const ['id', 'name'],
  );
  return PublicZoneResponse(
    id: json['id'] as String,
    name: json['name'] as String,
    additionalProperties:
        PublicZoneResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : PublicZoneResponse._readExtras(
            PublicZoneResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$PublicZoneResponseToJson(PublicZoneResponse instance) =>
    <String, dynamic>{'id': instance.id, 'name': instance.name};
