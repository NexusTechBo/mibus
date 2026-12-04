// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_neighbor.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusNeighbor _$BusNeighborFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['busId', 'internalNumber', 'gapM', 'gapMinutes'],
    disallowNullValues: const ['busId', 'internalNumber', 'gapM', 'gapMinutes'],
  );
  return BusNeighbor(
    busId: json['busId'] as String,
    internalNumber: json['internalNumber'] as String,
    gapM: BusNeighbor._read_gapM(json['gapM']),
    gapMinutes: BusNeighbor._read_gapMinutes(json['gapMinutes']),
    additionalProperties:
        BusNeighbor._extras(json, 'additionalProperties') == null
        ? const {}
        : BusNeighbor._readExtras(
            BusNeighbor._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusNeighborToJson(BusNeighbor instance) =>
    <String, dynamic>{
      'busId': instance.busId,
      'internalNumber': instance.internalNumber,
      'gapM': ?BusNeighbor._write_gapM(instance.gapM),
      'gapMinutes': ?BusNeighbor._write_gapMinutes(instance.gapMinutes),
    };
