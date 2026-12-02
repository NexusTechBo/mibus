// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'save_bus_request.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

SaveBusRequest _$SaveBusRequestFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'lineId',
      'plate',
      'internalNumber',
      'vehicleType',
      'capacity',
      'status',
    ],
    disallowNullValues: const [
      'lineId',
      'plate',
      'internalNumber',
      'vehicleType',
      'capacity',
      'status',
    ],
  );
  return SaveBusRequest(
    lineId: json['lineId'] as String,
    plate: json['plate'] as String,
    internalNumber: json['internalNumber'] as String,
    vehicleType: SaveBusRequest._read_vehicleType(json['vehicleType']),
    capacity: SaveBusRequest._read_capacity(json['capacity']),
    status: SaveBusRequest._read_status(json['status']),
    ownerId: json['ownerId'] as String?,
    additionalProperties:
        SaveBusRequest._extras(json, 'additionalProperties') == null
        ? const {}
        : SaveBusRequest._readExtras(
            SaveBusRequest._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$SaveBusRequestToJson(SaveBusRequest instance) =>
    <String, dynamic>{
      'lineId': instance.lineId,
      'plate': instance.plate,
      'internalNumber': instance.internalNumber,
      'vehicleType': ?SaveBusRequest._write_vehicleType(instance.vehicleType),
      'capacity': ?SaveBusRequest._write_capacity(instance.capacity),
      'status': ?SaveBusRequest._write_status(instance.status),
      'ownerId': ?instance.ownerId,
    };
