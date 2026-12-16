// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_driver_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateDriverRequest _$UpdateDriverRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'fullName',
      'ci',
      'phone',
      'licenseNumber',
      'licenseCategory',
      'licenseExpiresOn',
      'status',
      'version',
    ],
    disallowNullValues: const [
      'fullName',
      'ci',
      'phone',
      'licenseNumber',
      'licenseCategory',
      'licenseExpiresOn',
      'status',
      'version',
    ],
  );
  return UpdateDriverRequest(
    fullName: json['fullName'] as String,
    ci: json['ci'] as String,
    phone: json['phone'] as String,
    licenseNumber: json['licenseNumber'] as String,
    licenseCategory: json['licenseCategory'] as String,
    licenseExpiresOn: json['licenseExpiresOn'] as String,
    status: UpdateDriverRequest._read_status(json['status']),
    version: UpdateDriverRequest._read_version(json['version']),
    additionalProperties:
        UpdateDriverRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateDriverRequest._readExtras(
            UpdateDriverRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateDriverRequestToJson(
  UpdateDriverRequest instance,
) => <String, dynamic>{
  'fullName': instance.fullName,
  'ci': instance.ci,
  'phone': instance.phone,
  'licenseNumber': instance.licenseNumber,
  'licenseCategory': instance.licenseCategory,
  'licenseExpiresOn': instance.licenseExpiresOn,
  'status': ?UpdateDriverRequest._write_status(instance.status),
  'version': ?UpdateDriverRequest._write_version(instance.version),
};
