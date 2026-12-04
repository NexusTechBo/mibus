// GENERATED CODE - DO NOT MODIFY BY HAND

part of 'bus_neighbors.dart';

// **************************************************************************
// JsonSerializableGenerator
// **************************************************************************

BusNeighbors _$BusNeighborsFromJson(Map<String, dynamic> json) {
  $checkKeys(
    json,
    requiredKeys: const ['ahead', 'behind', 'computedAt'],
    disallowNullValues: const ['computedAt'],
  );
  return BusNeighbors(
    ahead: json['ahead'] == null
        ? null
        : BusNeighbor.fromJson(json['ahead'] as Map<String, dynamic>),
    behind: json['behind'] == null
        ? null
        : BusNeighbor.fromJson(json['behind'] as Map<String, dynamic>),
    computedAt: BusNeighbors._read_computedAt(json['computedAt']),
    additionalProperties:
        BusNeighbors._extras(json, 'additionalProperties') == null
        ? const {}
        : BusNeighbors._readExtras(
            BusNeighbors._extras(json, 'additionalProperties'),
          ),
  );
}

Map<String, dynamic> _$BusNeighborsToJson(BusNeighbors instance) =>
    <String, dynamic>{
      'ahead': instance.ahead?.toJson(),
      'behind': instance.behind?.toJson(),
      'computedAt': ?BusNeighbors._write_computedAt(instance.computedAt),
    };
