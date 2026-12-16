// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverResponse _$DriverResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'fullName',
      'ci',
      'phone',
      'licenseNumber',
      'licenseCategory',
      'licenseExpiresOn',
      'status',
      'hasDevice',
      'lastLoginAt',
      'createdAt',
      'updatedAt',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'fullName',
      'ci',
      'phone',
      'licenseNumber',
      'licenseCategory',
      'licenseExpiresOn',
      'status',
      'hasDevice',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return DriverResponse(
    id: json['id'] as String,
    fullName: json['fullName'] as String,
    ci: json['ci'] as String,
    phone: json['phone'] as String,
    licenseNumber: json['licenseNumber'] as String,
    licenseCategory: json['licenseCategory'] as String,
    licenseExpiresOn: json['licenseExpiresOn'] as String,
    status: DriverResponse._read_status(json['status']),
    hasDevice: json['hasDevice'] as bool,
    lastLoginAt: DriverResponse._read_lastLoginAt(json['lastLoginAt']),
    createdAt: DriverResponse._read_createdAt(json['createdAt']),
    updatedAt: DriverResponse._read_updatedAt(json['updatedAt']),
    version: DriverResponse._read_version(json['version']),
    additionalProperties:
        DriverResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverResponse._readExtras(
            DriverResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverResponseToJson(DriverResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'fullName': instance.fullName,
      'ci': instance.ci,
      'phone': instance.phone,
      'licenseNumber': instance.licenseNumber,
      'licenseCategory': instance.licenseCategory,
      'licenseExpiresOn': instance.licenseExpiresOn,
      'status': ?DriverResponse._write_status(instance.status),
      'hasDevice': instance.hasDevice,
      'lastLoginAt': DriverResponse._write_lastLoginAt(instance.lastLoginAt),
      'createdAt': ?DriverResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?DriverResponse._write_updatedAt(instance.updatedAt),
      'version': ?DriverResponse._write_version(instance.version),
    };
