// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'alert_type_counts.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

AlertTypeCounts _$AlertTypeCountsFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['offRoute', 'stopped', 'noSignal'],
    disallowNullValues: const ['offRoute', 'stopped', 'noSignal'],
  );
  return AlertTypeCounts(
    offRoute: AlertTypeCounts._read_offRoute(json['offRoute']),
    stopped: AlertTypeCounts._read_stopped(json['stopped']),
    noSignal: AlertTypeCounts._read_noSignal(json['noSignal']),
    additionalProperties:
        AlertTypeCounts._extras(json, 'additionalProperties') == null
        ? const {}
        : AlertTypeCounts._readExtras(
            AlertTypeCounts._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$AlertTypeCountsToJson(AlertTypeCounts instance) =>
    <String, dynamic>{
      'offRoute': ?AlertTypeCounts._write_offRoute(instance.offRoute),
      'stopped': ?AlertTypeCounts._write_stopped(instance.stopped),
      'noSignal': ?AlertTypeCounts._write_noSignal(instance.noSignal),
    };
