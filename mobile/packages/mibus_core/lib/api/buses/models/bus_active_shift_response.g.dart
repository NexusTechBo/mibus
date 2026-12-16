// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_active_shift_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusActiveShiftResponse _$BusActiveShiftResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'id',
      'driverId',
      'driverName',
      'direction',
      'startedAt',
    ],
    disallowNullValues: const [
      'id',
      'driverId',
      'driverName',
      'direction',
      'startedAt',
    ],
  );
  return BusActiveShiftResponse(
    id: json['id'] as String,
    driverId: json['driverId'] as String,
    driverName: json['driverName'] as String,
    direction: BusActiveShiftResponse._read_direction(json['direction']),
    startedAt: BusActiveShiftResponse._read_startedAt(json['startedAt']),
    additionalProperties:
        BusActiveShiftResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : BusActiveShiftResponse._readExtras(
            BusActiveShiftResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusActiveShiftResponseToJson(
  BusActiveShiftResponse instance,
) => <String, dynamic>{
  'id': instance.id,
  'driverId': instance.driverId,
  'driverName': instance.driverName,
  'direction': ?BusActiveShiftResponse._write_direction(instance.direction),
  'startedAt': ?BusActiveShiftResponse._write_startedAt(instance.startedAt),
};
