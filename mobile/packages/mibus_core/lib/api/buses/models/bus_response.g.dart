// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusResponse _$BusResponseFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'lineId',
      'lineCode',
      'ownerId',
      'ownerName',
      'plate',
      'internalNumber',
      'vehicleType',
      'capacity',
      'status',
      'createdAt',
      'updatedAt',
      'activeShift',
      'version',
    ],
    disallowNullValues: const [
      'id',
      'lineId',
      'lineCode',
      'plate',
      'internalNumber',
      'vehicleType',
      'capacity',
      'status',
      'createdAt',
      'updatedAt',
      'version',
    ],
  );
  return BusResponse(
    id: json['id'] as String,
    lineId: json['lineId'] as String,
    lineCode: json['lineCode'] as String,
    ownerId: json['ownerId'] as String?,
    ownerName: json['ownerName'] as String?,
    plate: json['plate'] as String,
    internalNumber: json['internalNumber'] as String,
    vehicleType: BusResponse._read_vehicleType(json['vehicleType']),
    capacity: BusResponse._read_capacity(json['capacity']),
    status: BusResponse._read_status(json['status']),
    createdAt: BusResponse._read_createdAt(json['createdAt']),
    updatedAt: BusResponse._read_updatedAt(json['updatedAt']),
    activeShift: json['activeShift'] == null
        ? null
        : BusActiveShiftResponse.fromJson(
            json['activeShift'] as Map<String, dynamic>,
          ),
    version: BusResponse._read_version(json['version']),
    additionalProperties:
        BusResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : BusResponse._readExtras(
            BusResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusResponseToJson(BusResponse instance) =>
    <String, dynamic>{
      'id': instance.id,
      'lineId': instance.lineId,
      'lineCode': instance.lineCode,
      'ownerId': instance.ownerId,
      'ownerName': instance.ownerName,
      'plate': instance.plate,
      'internalNumber': instance.internalNumber,
      'vehicleType': ?BusResponse._write_vehicleType(instance.vehicleType),
      'capacity': ?BusResponse._write_capacity(instance.capacity),
      'status': ?BusResponse._write_status(instance.status),
      'createdAt': ?BusResponse._write_createdAt(instance.createdAt),
      'updatedAt': ?BusResponse._write_updatedAt(instance.updatedAt),
      'activeShift': instance.activeShift?.toJson(),
      'version': ?BusResponse._write_version(instance.version),
    };
