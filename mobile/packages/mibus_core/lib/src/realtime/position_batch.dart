import 'json_fields.dart';
import 'position.dart';

/// A batch of positions sent by the driver app (1 to 500 per batch).
///
/// The driver always sends batches from its local queue: the normal send
/// and the resend after a signal loss are the same path.
final class PositionBatch {
  /// Creates a batch; [positions] must be ordered by [Position.seq].
  PositionBatch({required this.sessionId, required List<Position> positions})
    : positions = List.unmodifiable(positions);

  /// Parses the JSON contract of a batch.
  ///
  /// Throws a [FormatException] if the payload does not match.
  factory PositionBatch.fromJson(Map<String, Object?> json) {
    final rawPositions = json['positions'];
    if (rawPositions is! List) {
      throw FormatException(
        'Campo "positions": se esperaba una lista',
        rawPositions,
      );
    }
    return PositionBatch(
      sessionId: readString(json, 'sessionId'),
      positions: [
        for (final raw in rawPositions)
          Position.fromJson(asJsonObject(raw, 'positions[]')),
      ],
    );
  }

  /// The id generated each time the driver's tracking service starts.
  final String sessionId;

  /// The positions of the batch, ordered by [Position.seq].
  final List<Position> positions;

  /// The JSON contract of this batch.
  Map<String, Object?> toJson() => {
    'sessionId': sessionId,
    'positions': [for (final position in positions) position.toJson()],
  };
}
