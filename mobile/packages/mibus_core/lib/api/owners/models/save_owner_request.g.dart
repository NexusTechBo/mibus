// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'save_owner_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SaveOwnerRequest _$SaveOwnerRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['fullName'],
    disallowNullValues: const ['fullName'],
  );
  return SaveOwnerRequest(
    fullName: json['fullName'] as String,
    ci: json['ci'] as String?,
    phone: json['phone'] as String?,
    additionalProperties:
        SaveOwnerRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : SaveOwnerRequest._readExtras(
            SaveOwnerRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$SaveOwnerRequestToJson(SaveOwnerRequest instance) =>
    <String, dynamic>{
      'fullName': instance.fullName,
      'ci': ?instance.ci,
      'phone': ?instance.phone,
    };
