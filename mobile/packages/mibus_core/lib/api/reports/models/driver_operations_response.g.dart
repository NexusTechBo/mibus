// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_operations_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverOperationsResponse _$DriverOperationsResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'driverId',
      'fullName',
      'buses',
      'shifts',
      'completedTrips',
      'incompleteTrips',
      'serviceMinutes',
      'distanceKm',
      'alerts',
    ],
    disallowNullValues: const [
      'driverId',
      'fullName',
      'buses',
      'shifts',
      'completedTrips',
      'incompleteTrips',
      'serviceMinutes',
      'distanceKm',
      'alerts',
    ],
  );
  return DriverOperationsResponse(
    driverId: json['driverId'] as String,
    fullName: json['fullName'] as String,
    buses: (json['buses'] as List<dynamic>).map((e) => e as String).toList(),
    shifts: DriverOperationsResponse._read_shifts(json['shifts']),
    completedTrips: DriverOperationsResponse._read_completedTrips(
      json['completedTrips'],
    ),
    incompleteTrips: DriverOperationsResponse._read_incompleteTrips(
      json['incompleteTrips'],
    ),
    serviceMinutes: DriverOperationsResponse._read_serviceMinutes(
      json['serviceMinutes'],
    ),
    distanceKm: json['distanceKm'] as num,
    alerts: DriverOperationsResponse._read_alerts(json['alerts']),
    additionalProperties:
        DriverOperationsResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverOperationsResponse._readExtras(
            DriverOperationsResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverOperationsResponseToJson(
  DriverOperationsResponse instance,
) => <String, dynamic>{
  'driverId': instance.driverId,
  'fullName': instance.fullName,
  'buses': instance.buses,
  'shifts': ?DriverOperationsResponse._write_shifts(instance.shifts),
  'completedTrips': ?DriverOperationsResponse._write_completedTrips(
    instance.completedTrips,
  ),
  'incompleteTrips': ?DriverOperationsResponse._write_incompleteTrips(
    instance.incompleteTrips,
  ),
  'serviceMinutes': ?DriverOperationsResponse._write_serviceMinutes(
    instance.serviceMinutes,
  ),
  'distanceKm': instance.distanceKm,
  'alerts': ?DriverOperationsResponse._write_alerts(instance.alerts),
};
