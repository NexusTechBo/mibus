// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'update_bus_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

UpdateBusRequest _$UpdateBusRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'lineId',
      'plate',
      'internalNumber',
      'vehicleType',
      'capacity',
      'status',
      'version',
    ],
    disallowNullValues: const [
      'lineId',
      'plate',
      'internalNumber',
      'vehicleType',
      'capacity',
      'status',
      'version',
    ],
  );
  return UpdateBusRequest(
    lineId: json['lineId'] as String,
    plate: json['plate'] as String,
    internalNumber: json['internalNumber'] as String,
    vehicleType: UpdateBusRequest._read_vehicleType(json['vehicleType']),
    capacity: UpdateBusRequest._read_capacity(json['capacity']),
    status: UpdateBusRequest._read_status(json['status']),
    version: UpdateBusRequest._read_version(json['version']),
    ownerId: json['ownerId'] as String?,
    additionalProperties:
        UpdateBusRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : UpdateBusRequest._readExtras(
            UpdateBusRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$UpdateBusRequestToJson(UpdateBusRequest instance) =>
    <String, dynamic>{
      'lineId': instance.lineId,
      'plate': instance.plate,
      'internalNumber': instance.internalNumber,
      'vehicleType': ?UpdateBusRequest._write_vehicleType(instance.vehicleType),
      'capacity': ?UpdateBusRequest._write_capacity(instance.capacity),
      'status': ?UpdateBusRequest._write_status(instance.status),
      'version': ?UpdateBusRequest._write_version(instance.version),
      'ownerId': ?instance.ownerId,
    };
