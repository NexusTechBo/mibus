import 'package:mibus_core/mibus_core.dart';

import '../app/format.dart';

typedef ArrivalCandidate = ({String busId, int etaSeconds});

final class ArrivalAlert {
  const ArrivalAlert({
    required this.lineId,
    required this.direction,
    required this.lineCode,
    required this.createdAt,
    required this.expiresAt,
    this.destination,
    this.ignoredBusIds = const {},
    this.scheduledAt,
  });

  final String lineId;

  final Direction direction;

  final String lineCode;

  final String? destination;

  final DateTime createdAt;

  final DateTime expiresAt;

  final Set<String> ignoredBusIds;

  final DateTime? scheduledAt;

  ({String lineId, Direction direction}) get key =>
      (lineId: lineId, direction: direction);

  String get title => destination == null
      ? 'Línea $lineCode'
      : 'Línea $lineCode · hacia $destination';

  ArrivalAlert withScheduledAt(DateTime? at) => ArrivalAlert(
    lineId: lineId,
    direction: direction,
    lineCode: lineCode,
    destination: destination,
    createdAt: createdAt,
    expiresAt: expiresAt,
    ignoredBusIds: ignoredBusIds,
    scheduledAt: at,
  );

  Map<String, Object?> toJson() => {
    'lineId': lineId,
    'direction': direction.wireName,
    'lineCode': lineCode,
    'destination': destination,
    'createdAt': createdAt.toUtc().toIso8601String(),
    'expiresAt': expiresAt.toUtc().toIso8601String(),
    'ignoredBusIds': ignoredBusIds.toList(),
    'scheduledAt': scheduledAt?.toUtc().toIso8601String(),
  };

  static ArrivalAlert? tryFromJson(Object? json) {
    if (json is! Map) return null;
    final lineId = json['lineId'];
    final direction = _direction(json['direction']);
    final lineCode = json['lineCode'];
    final destination = json['destination'];
    final createdAt = _date(json['createdAt']);
    final expiresAt = _date(json['expiresAt']);
    final ignored = json['ignoredBusIds'];
    if (lineId is! String ||
        direction == null ||
        lineCode is! String ||
        createdAt == null ||
        expiresAt == null) {
      return null;
    }
    return ArrivalAlert(
      lineId: lineId,
      direction: direction,
      lineCode: lineCode,
      destination: destination is String ? destination : null,
      createdAt: createdAt,
      expiresAt: expiresAt,
      ignoredBusIds: {
        if (ignored is List)
          for (final id in ignored)
            if (id is String) id,
      },
      scheduledAt: _date(json['scheduledAt']),
    );
  }

  static Direction? _direction(Object? value) {
    for (final direction in Direction.values) {
      if (direction.wireName == value) return direction;
    }
    return null;
  }

  static DateTime? _date(Object? value) =>
      value is String ? DateTime.tryParse(value)?.toUtc() : null;
}

final class AlertEstimate {
  const AlertEstimate({required this.etaSeconds, required this.at});

  final int etaSeconds;

  final DateTime at;
}

final class AlertSchedule {
  const AlertSchedule({required this.at, required this.body});

  final DateTime at;

  final String body;
}

final class ArrivalAlertPolicy {
  const ArrivalAlertPolicy({
    this.threshold = const Duration(minutes: 3),
    this.lifetime = const Duration(minutes: 45),
    this.minimumLead = const Duration(seconds: 5),
  });

  final Duration threshold;

  final Duration lifetime;

  final Duration minimumLead;

  int get thresholdMinutes => threshold.inMinutes;

  ArrivalAlert create({
    required String lineId,
    required Direction direction,
    required String lineCode,
    String? destination,
    required DateTime now,
    Iterable<ArrivalCandidate> current = const [],
  }) => ArrivalAlert(
    lineId: lineId,
    direction: direction,
    lineCode: lineCode,
    destination: destination,
    createdAt: now.toUtc(),
    expiresAt: now.toUtc().add(lifetime),
    ignoredBusIds: {
      for (final candidate in current)
        if (_within(candidate.etaSeconds)) candidate.busId,
    },
  );

  bool isExpired(ArrivalAlert alert, DateTime now) =>
      !now.toUtc().isBefore(alert.expiresAt);

  bool deliveredWhileAway(ArrivalAlert alert, DateTime now) {
    final at = alert.scheduledAt;
    return at != null && !now.toUtc().isBefore(at);
  }

  ArrivalCandidate? closest(
    ArrivalAlert alert,
    Iterable<ArrivalCandidate> candidates,
  ) {
    ArrivalCandidate? best;
    for (final candidate in candidates) {
      if (alert.ignoredBusIds.contains(candidate.busId)) continue;
      if (best == null || candidate.etaSeconds < best.etaSeconds) {
        best = candidate;
      }
    }
    return best;
  }

  bool shouldFire(ArrivalCandidate? closest) =>
      closest != null && _within(closest.etaSeconds);

  String liveBody(ArrivalAlert alert, int etaSeconds) =>
      etaSeconds <= arrivingSeconds
      ? 'La ${alert.lineCode} está llegando'
      : 'La ${alert.lineCode} llega en ~${etaMinutes(etaSeconds)} min';

  AlertSchedule? schedule(
    ArrivalAlert alert,
    AlertEstimate? estimate,
    DateTime now,
  ) {
    if (estimate == null || isExpired(alert, now)) return null;
    final fireAt = estimate.at.toUtc().add(
      Duration(seconds: estimate.etaSeconds) - threshold,
    );
    if (!fireAt.isBefore(alert.expiresAt)) return null;
    final earliest = now.toUtc().add(minimumLead);
    return AlertSchedule(
      at: fireAt.isBefore(earliest) ? earliest : fireAt,
      body: 'La ${alert.lineCode} llegaría en ~$thresholdMinutes min',
    );
  }

  bool _within(int etaSeconds) => etaSeconds <= threshold.inSeconds;
}
