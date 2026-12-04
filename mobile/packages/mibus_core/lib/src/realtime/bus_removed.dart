import 'direction.dart';
import 'json_fields.dart';

enum BusRemovedReason {
  directionChanged('DirectionChanged'),

  shiftEnded('ShiftEnded');

  const BusRemovedReason(this.wireName);

  final String wireName;

  static BusRemovedReason? tryFromJson(Object? value) {
    for (final reason in values) {
      if (reason.wireName == value) return reason;
    }
    return null;
  }

  String toJson() => wireName;
}

final class BusRemoved {
  const BusRemoved({
    required this.busId,
    required this.lineId,
    required this.direction,
    this.reason,
  });

  factory BusRemoved.fromJson(Map<String, Object?> json) => BusRemoved(
    busId: readString(json, 'busId'),
    lineId: readString(json, 'lineId'),
    direction: Direction.fromJson(json['direction']),
    reason: BusRemovedReason.tryFromJson(json['reason']),
  );

  final String busId;

  final String lineId;

  final Direction direction;

  final BusRemovedReason? reason;

  Map<String, Object?> toJson() => {
    'busId': busId,
    'lineId': lineId,
    'direction': direction.toJson(),
    'reason': reason?.toJson(),
  };

  @override
  bool operator ==(Object other) =>
      other is BusRemoved &&
      other.busId == busId &&
      other.lineId == lineId &&
      other.direction == direction &&
      other.reason == reason;

  @override
  int get hashCode => Object.hash(busId, lineId, direction, reason);

  @override
  String toString() =>
      'BusRemoved(busId: $busId, direction: ${direction.wireName}, '
      'reason: ${reason?.wireName})';
}
