// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'create_driver_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

CreateDriverRequest _$CreateDriverRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'fullName',
      'ci',
      'phone',
      'licenseNumber',
      'licenseCategory',
      'licenseExpiresOn',
    ],
    disallowNullValues: const [
      'fullName',
      'ci',
      'phone',
      'licenseNumber',
      'licenseCategory',
      'licenseExpiresOn',
    ],
  );
  return CreateDriverRequest(
    fullName: json['fullName'] as String,
    ci: json['ci'] as String,
    phone: json['phone'] as String,
    licenseNumber: json['licenseNumber'] as String,
    licenseCategory: json['licenseCategory'] as String,
    licenseExpiresOn: json['licenseExpiresOn'] as String,
    additionalProperties:
        CreateDriverRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : CreateDriverRequest._readExtras(
            CreateDriverRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$CreateDriverRequestToJson(
  CreateDriverRequest instance,
) => <String, dynamic>{
  'fullName': instance.fullName,
  'ci': instance.ci,
  'phone': instance.phone,
  'licenseNumber': instance.licenseNumber,
  'licenseCategory': instance.licenseCategory,
  'licenseExpiresOn': instance.licenseExpiresOn,
};
