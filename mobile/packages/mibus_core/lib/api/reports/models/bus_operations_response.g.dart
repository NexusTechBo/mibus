// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_operations_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusOperationsResponse _$BusOperationsResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'busId',
      'internalNumber',
      'plate',
      'lineCode',
      'drivers',
      'completedTrips',
      'incompleteTrips',
      'serviceMinutes',
      'distanceKm',
      'alerts',
    ],
    disallowNullValues: const [
      'busId',
      'internalNumber',
      'plate',
      'lineCode',
      'drivers',
      'completedTrips',
      'incompleteTrips',
      'serviceMinutes',
      'distanceKm',
      'alerts',
    ],
  );
  return BusOperationsResponse(
    busId: json['busId'] as String,
    internalNumber: json['internalNumber'] as String,
    plate: json['plate'] as String,
    lineCode: json['lineCode'] as String,
    drivers: (json['drivers'] as List<dynamic>)
        .map((e) => e as String)
        .toList(),
    completedTrips: BusOperationsResponse._read_completedTrips(
      json['completedTrips'],
    ),
    incompleteTrips: BusOperationsResponse._read_incompleteTrips(
      json['incompleteTrips'],
    ),
    serviceMinutes: BusOperationsResponse._read_serviceMinutes(
      json['serviceMinutes'],
    ),
    distanceKm: json['distanceKm'] as num,
    alerts: BusOperationsResponse._read_alerts(json['alerts']),
    additionalProperties:
        BusOperationsResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : BusOperationsResponse._readExtras(
            BusOperationsResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusOperationsResponseToJson(
  BusOperationsResponse instance,
) => <String, dynamic>{
  'busId': instance.busId,
  'internalNumber': instance.internalNumber,
  'plate': instance.plate,
  'lineCode': instance.lineCode,
  'drivers': instance.drivers,
  'completedTrips': ?BusOperationsResponse._write_completedTrips(
    instance.completedTrips,
  ),
  'incompleteTrips': ?BusOperationsResponse._write_incompleteTrips(
    instance.incompleteTrips,
  ),
  'serviceMinutes': ?BusOperationsResponse._write_serviceMinutes(
    instance.serviceMinutes,
  ),
  'distanceKm': instance.distanceKm,
  'alerts': ?BusOperationsResponse._write_alerts(instance.alerts),
};
