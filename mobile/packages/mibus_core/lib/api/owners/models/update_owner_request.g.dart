// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_owner_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateOwnerRequest _$UpdateOwnerRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['fullName', 'version'],
    disallowNullValues: const ['fullName', 'version'],
  );
  return UpdateOwnerRequest(
    fullName: json['fullName'] as String,
    version: UpdateOwnerRequest._read_version(json['version']),
    ci: json['ci'] as String?,
    phone: json['phone'] as String?,
    additionalProperties:
        UpdateOwnerRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateOwnerRequest._readExtras(
            UpdateOwnerRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateOwnerRequestToJson(UpdateOwnerRequest instance) =>
    <String, dynamic>{
      'fullName': instance.fullName,
      'version': ?UpdateOwnerRequest._write_version(instance.version),
      'ci': ?instance.ci,
      'phone': ?instance.phone,
    };
