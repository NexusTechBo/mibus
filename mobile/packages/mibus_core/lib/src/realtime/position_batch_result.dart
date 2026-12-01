import 'json_fields.dart';

final class PositionBatchResult {
  const PositionBatchResult({
    required this.accepted,
    required this.duplicates,
    required this.rejected,
    required this.lastSeq,
  });

  factory PositionBatchResult.fromJson(Map<String, Object?> json) =>
      PositionBatchResult(
        accepted: readInt(json, 'accepted'),
        duplicates: readInt(json, 'duplicates'),
        rejected: readInt(json, 'rejected'),
        lastSeq: readInt(json, 'lastSeq'),
      );

  final int accepted;

  final int duplicates;

  final int rejected;

  final int lastSeq;

  Map<String, Object?> toJson() => {
    'accepted': accepted,
    'duplicates': duplicates,
    'rejected': rejected,
    'lastSeq': lastSeq,
  };

  @override
  bool operator ==(Object other) =>
      other is PositionBatchResult &&
      other.accepted == accepted &&
      other.duplicates == duplicates &&
      other.rejected == rejected &&
      other.lastSeq == lastSeq;

  @override
  int get hashCode => Object.hash(accepted, duplicates, rejected, lastSeq);

  @override
  String toString() =>
      'PositionBatchResult(accepted: $accepted, duplicates: $duplicates, '
      'rejected: $rejected, lastSeq: $lastSeq)';
}
