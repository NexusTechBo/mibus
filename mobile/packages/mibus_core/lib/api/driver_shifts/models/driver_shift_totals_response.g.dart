// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_shift_totals_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverShiftTotalsResponse _$DriverShiftTotalsResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['shifts', 'trips', 'durationMinutes', 'distanceKm'],
    disallowNullValues: const ['shifts', 'trips', 'durationMinutes'],
  );
  return DriverShiftTotalsResponse(
    shifts: DriverShiftTotalsResponse._read_shifts(json['shifts']),
    trips: DriverShiftTotalsResponse._read_trips(json['trips']),
    durationMinutes: DriverShiftTotalsResponse._read_durationMinutes(
      json['durationMinutes'],
    ),
    distanceKm: json['distanceKm'] as num?,
    additionalProperties:
        DriverShiftTotalsResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverShiftTotalsResponse._readExtras(
            DriverShiftTotalsResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverShiftTotalsResponseToJson(
  DriverShiftTotalsResponse instance,
) => <String, dynamic>{
  'shifts': ?DriverShiftTotalsResponse._write_shifts(instance.shifts),
  'trips': ?DriverShiftTotalsResponse._write_trips(instance.trips),
  'durationMinutes': ?DriverShiftTotalsResponse._write_durationMinutes(
    instance.durationMinutes,
  ),
  'distanceKm': instance.distanceKm,
};
