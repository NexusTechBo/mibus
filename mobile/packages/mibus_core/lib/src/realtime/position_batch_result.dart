import 'json_fields.dart';

/// The server's confirmation of a batch of positions.
///
/// Rejected positions are also confirmed so the driver does not resend
/// them forever. The driver deletes every queued position with
/// `seq <= lastSeq`.
final class PositionBatchResult {
  /// Creates a confirmation.
  const PositionBatchResult({
    required this.accepted,
    required this.duplicates,
    required this.rejected,
    required this.lastSeq,
  });

  /// Parses the JSON contract of a confirmation.
  ///
  /// Throws a [FormatException] if the payload does not match.
  factory PositionBatchResult.fromJson(Map<String, Object?> json) =>
      PositionBatchResult(
        accepted: readInt(json, 'accepted'),
        duplicates: readInt(json, 'duplicates'),
        rejected: readInt(json, 'rejected'),
        lastSeq: readInt(json, 'lastSeq'),
      );

  /// The number of new positions stored.
  final int accepted;

  /// The number of positions already received before.
  final int duplicates;

  /// The number of positions rejected by validation.
  final int rejected;

  /// The highest `seq` processed in the batch.
  final int lastSeq;

  /// The JSON contract of this confirmation.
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
