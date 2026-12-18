// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'operations_totals_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

OperationsTotalsResponse _$OperationsTotalsResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'completedTrips',
      'incompleteTrips',
      'unmeasuredTrips',
      'serviceMinutes',
      'distanceKm',
      'shifts',
      'buses',
      'drivers',
      'avgTripMinutes',
      'medianHeadwayMinutes',
      'alerts',
    ],
    disallowNullValues: const [
      'completedTrips',
      'incompleteTrips',
      'unmeasuredTrips',
      'serviceMinutes',
      'distanceKm',
      'shifts',
      'buses',
      'drivers',
      'avgTripMinutes',
      'alerts',
    ],
  );
  return OperationsTotalsResponse(
    completedTrips: OperationsTotalsResponse._read_completedTrips(
      json['completedTrips'],
    ),
    incompleteTrips: OperationsTotalsResponse._read_incompleteTrips(
      json['incompleteTrips'],
    ),
    unmeasuredTrips: OperationsTotalsResponse._read_unmeasuredTrips(
      json['unmeasuredTrips'],
    ),
    serviceMinutes: OperationsTotalsResponse._read_serviceMinutes(
      json['serviceMinutes'],
    ),
    distanceKm: json['distanceKm'] as num,
    shifts: OperationsTotalsResponse._read_shifts(json['shifts']),
    buses: OperationsTotalsResponse._read_buses(json['buses']),
    drivers: OperationsTotalsResponse._read_drivers(json['drivers']),
    avgTripMinutes: TripMinutesByDirection.fromJson(
      json['avgTripMinutes'] as Map<String, dynamic>,
    ),
    medianHeadwayMinutes: json['medianHeadwayMinutes'] as num?,
    alerts: AlertTypeCounts.fromJson(json['alerts'] as Map<String, dynamic>),
    additionalProperties:
        OperationsTotalsResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : OperationsTotalsResponse._readExtras(
            OperationsTotalsResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$OperationsTotalsResponseToJson(
  OperationsTotalsResponse instance,
) => <String, dynamic>{
  'completedTrips': ?OperationsTotalsResponse._write_completedTrips(
    instance.completedTrips,
  ),
  'incompleteTrips': ?OperationsTotalsResponse._write_incompleteTrips(
    instance.incompleteTrips,
  ),
  'unmeasuredTrips': ?OperationsTotalsResponse._write_unmeasuredTrips(
    instance.unmeasuredTrips,
  ),
  'serviceMinutes': ?OperationsTotalsResponse._write_serviceMinutes(
    instance.serviceMinutes,
  ),
  'distanceKm': instance.distanceKm,
  'shifts': ?OperationsTotalsResponse._write_shifts(instance.shifts),
  'buses': ?OperationsTotalsResponse._write_buses(instance.buses),
  'drivers': ?OperationsTotalsResponse._write_drivers(instance.drivers),
  'avgTripMinutes': instance.avgTripMinutes.toJson(),
  'medianHeadwayMinutes': instance.medianHeadwayMinutes,
  'alerts': instance.alerts.toJson(),
};
