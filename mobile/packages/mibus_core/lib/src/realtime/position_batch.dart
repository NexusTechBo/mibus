import 'json_fields.dart';
import 'position.dart';

final class PositionBatch {
  PositionBatch({required this.sessionId, required List<Position> positions})
    : positions = List.unmodifiable(positions);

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

  final String sessionId;

  final List<Position> positions;

  Map<String, Object?> toJson() => {
    'sessionId': sessionId,
    'positions': [for (final position in positions) position.toJson()],
  };
}
