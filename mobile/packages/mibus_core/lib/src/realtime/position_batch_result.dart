import 'dart:convert';

import '../../api/driver_shifts/models/bus_neighbors.dart';
import 'json_fields.dart';

final class PositionBatchResult {
  const PositionBatchResult({
    required this.accepted,
    required this.duplicates,
    required this.rejected,
    required this.lastSeq,
    this.neighbors,
  });

  factory PositionBatchResult.fromJson(Map<String, Object?> json) =>
      PositionBatchResult(
        accepted: readInt(json, 'accepted'),
        duplicates: readInt(json, 'duplicates'),
        rejected: readInt(json, 'rejected'),
        lastSeq: readInt(json, 'lastSeq'),
        neighbors: _tryReadNeighbors(json['neighbors']),
      );

  final int accepted;

  final int duplicates;

  final int rejected;

  final int lastSeq;

  final BusNeighbors? neighbors;

  Map<String, Object?> toJson() => {
    'accepted': accepted,
    'duplicates': duplicates,
    'rejected': rejected,
    'lastSeq': lastSeq,
    if (neighbors case final value?) 'neighbors': value.toJson(),
  };

  @override
  bool operator ==(Object other) =>
      other is PositionBatchResult &&
      other.accepted == accepted &&
      other.duplicates == duplicates &&
      other.rejected == rejected &&
      other.lastSeq == lastSeq &&
      jsonEncode(other.neighbors?.toJson()) == jsonEncode(neighbors?.toJson());

  @override
  int get hashCode => Object.hash(accepted, duplicates, rejected, lastSeq);

  @override
  String toString() =>
      'PositionBatchResult(accepted: $accepted, duplicates: $duplicates, '
      'rejected: $rejected, lastSeq: $lastSeq, '
      'neighbors: ${jsonEncode(neighbors?.toJson())})';
}

BusNeighbors? _tryReadNeighbors(Object? value) {
  if (value is! Map) return null;
  try {
    return BusNeighbors.fromJson(_jsonTree(value) as Map<String, Object?>);
  } on Object {
    return null;
  }
}

Object? _jsonTree(Object? value) => switch (value) {
  final Map<Object?, Object?> map => {
    for (final MapEntry(:key, :value) in map.entries)
      key.toString(): _jsonTree(value),
  },
  final List<Object?> list => [for (final item in list) _jsonTree(item)],
  _ => value,
};
