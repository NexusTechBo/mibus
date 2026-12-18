// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'operations_day_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

OperationsDayResponse _$OperationsDayResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const [
      'date',
      'completedTrips',
      'incompleteTrips',
      'serviceMinutes',
      'distanceKm',
      'alerts',
    ],
    disallowNullValues: const [
      'date',
      'completedTrips',
      'incompleteTrips',
      'serviceMinutes',
      'distanceKm',
      'alerts',
    ],
  );
  return OperationsDayResponse(
    date: json['date'] as String,
    completedTrips: OperationsDayResponse._read_completedTrips(
      json['completedTrips'],
    ),
    incompleteTrips: OperationsDayResponse._read_incompleteTrips(
      json['incompleteTrips'],
    ),
    serviceMinutes: OperationsDayResponse._read_serviceMinutes(
      json['serviceMinutes'],
    ),
    distanceKm: json['distanceKm'] as num,
    alerts: OperationsDayResponse._read_alerts(json['alerts']),
    additionalProperties:
        OperationsDayResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : OperationsDayResponse._readExtras(
            OperationsDayResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$OperationsDayResponseToJson(
  OperationsDayResponse instance,
) => <String, dynamic>{
  'date': instance.date,
  'completedTrips': ?OperationsDayResponse._write_completedTrips(
    instance.completedTrips,
  ),
  'incompleteTrips': ?OperationsDayResponse._write_incompleteTrips(
    instance.incompleteTrips,
  ),
  'serviceMinutes': ?OperationsDayResponse._write_serviceMinutes(
    instance.serviceMinutes,
  ),
  'distanceKm': instance.distanceKm,
  'alerts': ?OperationsDayResponse._write_alerts(instance.alerts),
};
