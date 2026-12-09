import 'dart:convert';

import '../../api/driver_shifts/models/bus_neighbors.dart';
import '../../api/driver_shifts/models/bus_progress.dart';
import 'json_fields.dart';

final class PositionBatchResult {
  const PositionBatchResult({
    required this.accepted,
    required this.duplicates,
    required this.rejected,
    required this.lastSeq,
    this.neighbors,
    this.progress,
    this.shiftClosed = false,
  });

  factory PositionBatchResult.fromJson(Map<String, Object?> json) =>
      PositionBatchResult(
        accepted: readInt(json, 'accepted'),
        duplicates: readInt(json, 'duplicates'),
        rejected: readInt(json, 'rejected'),
        lastSeq: readInt(json, 'lastSeq'),
        neighbors: _tryRead(json['neighbors'], BusNeighbors.fromJson),
        progress: _tryRead(json['progress'], BusProgress.fromJson),
        shiftClosed: json['shiftClosed'] == true,
      );

  final int accepted;

  final int duplicates;

  final int rejected;

  final int lastSeq;

  final BusNeighbors? neighbors;

  final BusProgress? progress;

  final bool shiftClosed;

  Map<String, Object?> toJson() => {
    'accepted': accepted,
    'duplicates': duplicates,
    'rejected': rejected,
    'lastSeq': lastSeq,
    if (neighbors case final value?) 'neighbors': value.toJson(),
    if (progress case final value?) 'progress': value.toJson(),
    'shiftClosed': shiftClosed,
  };

  @override
  bool operator ==(Object other) =>
      other is PositionBatchResult &&
      other.accepted == accepted &&
      other.duplicates == duplicates &&
      other.rejected == rejected &&
      other.lastSeq == lastSeq &&
      other.shiftClosed == shiftClosed &&
      jsonEncode(other.neighbors?.toJson()) ==
          jsonEncode(neighbors?.toJson()) &&
      jsonEncode(other.progress?.toJson()) == jsonEncode(progress?.toJson());

  @override
  int get hashCode =>
      Object.hash(accepted, duplicates, rejected, lastSeq, shiftClosed);

  @override
  String toString() =>
      'PositionBatchResult(accepted: $accepted, duplicates: $duplicates, '
      'rejected: $rejected, lastSeq: $lastSeq, '
      'neighbors: ${jsonEncode(neighbors?.toJson())}, '
      'progress: ${jsonEncode(progress?.toJson())}, '
      'shiftClosed: $shiftClosed)';
}

T? _tryRead<T>(Object? value, T Function(Map<String, Object?> json) parse) {
  if (value is! Map) return null;
  try {
    return parse(_jsonTree(value) as Map<String, Object?>);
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
