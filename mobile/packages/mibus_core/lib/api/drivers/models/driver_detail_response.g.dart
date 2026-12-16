// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_detail_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverDetailResponse _$DriverDetailResponseFromJson(Map<String, dynamic> json) {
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
      'device',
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
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return DriverDetailResponse(
    id: json['id'] as String,
    fullName: json['fullName'] as String,
    ci: json['ci'] as String,
    phone: json['phone'] as String,
    licenseNumber: json['licenseNumber'] as String,
    licenseCategory: json['licenseCategory'] as String,
    licenseExpiresOn: json['licenseExpiresOn'] as String,
    status: DriverDetailResponse._read_status(json['status']),
    device: json['device'] == null
        ? null
        : DriverDevice.fromJson(json['device'] as Map<String, dynamic>),
    lastLoginAt: DriverDetailResponse._read_lastLoginAt(json['lastLoginAt']),
    createdAt: DriverDetailResponse._read_createdAt(json['createdAt']),
    updatedAt: DriverDetailResponse._read_updatedAt(json['updatedAt']),
    version: DriverDetailResponse._read_version(json['version']),
    additionalProperties:
        DriverDetailResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverDetailResponse._readExtras(
            DriverDetailResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverDetailResponseToJson(
  DriverDetailResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'fullName': instance.fullName,
  'ci': instance.ci,
  'phone': instance.phone,
  'licenseNumber': instance.licenseNumber,
  'licenseCategory': instance.licenseCategory,
  'licenseExpiresOn': instance.licenseExpiresOn,
  'status': ?DriverDetailResponse._write_status(instance.status),
  'device': instance.device?.toJson(),
  'lastLoginAt': DriverDetailResponse._write_lastLoginAt(instance.lastLoginAt),
  'createdAt': ?DriverDetailResponse._write_createdAt(instance.createdAt),
  'updatedAt': ?DriverDetailResponse._write_updatedAt(instance.updatedAt),
  'version': ?DriverDetailResponse._write_version(instance.version),
};
