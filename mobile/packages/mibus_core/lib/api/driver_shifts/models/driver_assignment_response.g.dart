// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_assignment_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverAssignmentResponse _$DriverAssignmentResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['driver', 'activeShift', 'suggestedBus'],
    disallowNullValues: const ['driver'],
  );
  return DriverAssignmentResponse(
    driver: AssignedDriverResponse.fromJson(
      json['driver'] as Map<String, dynamic>,
    ),
    activeShift: json['activeShift'] == null
        ? null
        : DriverShiftResponse.fromJson(
            json['activeShift'] as Map<String, dynamic>,
          ),
    suggestedBus: json['suggestedBus'] == null
        ? null
        : DriverBusOptionResponse.fromJson(
            json['suggestedBus'] as Map<String, dynamic>,
          ),
    neighbors: json['neighbors'] == null
        ? null
        : BusNeighbors.fromJson(json['neighbors'] as Map<String, dynamic>),
    progress: json['progress'] == null
        ? null
        : BusProgress.fromJson(json['progress'] as Map<String, dynamic>),
    additionalProperties:
        DriverAssignmentResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverAssignmentResponse._readExtras(
            DriverAssignmentResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverAssignmentResponseToJson(
  DriverAssignmentResponse instance,
) => <String, dynamic>{
  'driver': instance.driver.toJson(),
  'activeShift': instance.activeShift?.toJson(),
  'suggestedBus': instance.suggestedBus?.toJson(),
  'neighbors': ?instance.neighbors?.toJson(),
  'progress': ?instance.progress?.toJson(),
};
