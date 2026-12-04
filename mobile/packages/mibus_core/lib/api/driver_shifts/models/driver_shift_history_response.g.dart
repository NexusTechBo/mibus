// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'driver_shift_history_response.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

DriverShiftHistoryResponse _$DriverShiftHistoryResponseFromJson(
  Map<String, dynamic> json,
) {
  $checkKeys(
    json,
    requiredKeys: const ['period', 'from', 'totals', 'shifts'],
    disallowNullValues: const ['period', 'from', 'totals', 'shifts'],
  );
  return DriverShiftHistoryResponse(
    period: DriverShiftHistoryResponse._read_period(json['period']),
    from: DriverShiftHistoryResponse._read_from(json['from']),
    totals: DriverShiftTotalsResponse.fromJson(
      json['totals'] as Map<String, dynamic>,
    ),
    shifts: PagedResultOfDriverShiftSummaryResponse.fromJson(
      json['shifts'] as Map<String, dynamic>,
    ),
    additionalProperties:
        DriverShiftHistoryResponse._extras(json, 'additionalProperties') == null
        ? const {}
        : DriverShiftHistoryResponse._readExtras(
            DriverShiftHistoryResponse._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$DriverShiftHistoryResponseToJson(
  DriverShiftHistoryResponse instance,
) => <String, dynamic>{
  'period': ?DriverShiftHistoryResponse._write_period(instance.period),
  'from': ?DriverShiftHistoryResponse._write_from(instance.from),
  'totals': instance.totals.toJson(),
  'shifts': instance.shifts.toJson(),
};
