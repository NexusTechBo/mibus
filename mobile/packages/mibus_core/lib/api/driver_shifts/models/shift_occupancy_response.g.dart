// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'shift_occupancy_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

ShiftOccupancyResponse _$ShiftOccupancyResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['level', 'reportedAt'],
    disallowNullValues: const ['level', 'reportedAt'],
  );
  return ShiftOccupancyResponse(
    level: ShiftOccupancyResponse._read_level(json['level']),
    reportedAt: ShiftOccupancyResponse._read_reportedAt(json['reportedAt']),
    additionalProperties:
        ShiftOccupancyResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : ShiftOccupancyResponse._readExtras(
            ShiftOccupancyResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$ShiftOccupancyResponseToJson(
  ShiftOccupancyResponse instance,
) => <String, dynamic>{
  'level': ?ShiftOccupancyResponse._write_level(instance.level),
  'reportedAt': ?ShiftOccupancyResponse._write_reportedAt(instance.reportedAt),
};
