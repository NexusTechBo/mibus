import 'package:mibus_core/api.dart';

const int trackingProtocolVersion = 1;

enum TrackingState {
  starting,
  sharing,
  offline,
  gpsOff,
  gpsWeak,
  authLost,
  shiftClosed,
  stopping,
}

enum StopReason { ended, shiftClosed, authLost, error }

final class TrackingStatus {
  const TrackingStatus({
    required this.state,
    required this.sessionId,
    required this.startedAt,
    this.lastFixAt,
    this.lastAccuracyM,
    this.lastConfirmedAt,
    this.pending = 0,
    this.neighbors,
    this.progress,
    this.enqueued = 0,
    this.confirmed = 0,
    this.discardedInaccurate = 0,
    this.discardedInvalid = 0,
    this.discardedNoShift = 0,
    this.droppedOverflow = 0,
    this.gpsRestarts = 0,
    this.lastError,
    this.lastErrorAt,
  });

  factory TrackingStatus.fromMap(Map<Object?, Object?> map) {
    final state = _enumByName(TrackingState.values, map['state']);
    final sessionId = map['sessionId'];
    final startedAt = _readTime(map['startedAt']);
    if (state == null || sessionId is! String || startedAt == null) {
      throw FormatException('TrackingStatus incompleto', map);
    }
    return TrackingStatus(
      state: state,
      sessionId: sessionId,
      startedAt: startedAt,
      lastFixAt: _readTime(map['lastFixAt']),
      lastAccuracyM: _readDouble(map['lastAccuracyM']),
      lastConfirmedAt: _readTime(map['lastConfirmedAt']),
      pending: _readInt(map['pending']),
      neighbors: _readJson(map['neighbors'], BusNeighbors.fromJson),
      progress: _readJson(map['progress'], BusProgress.fromJson),
      enqueued: _readInt(map['enqueued']),
      confirmed: _readInt(map['confirmed']),
      discardedInaccurate: _readInt(map['discardedInaccurate']),
      discardedInvalid: _readInt(map['discardedInvalid']),
      discardedNoShift: _readInt(map['discardedNoShift']),
      droppedOverflow: _readInt(map['droppedOverflow']),
      gpsRestarts: _readInt(map['gpsRestarts']),
      lastError: map['lastError'] is String ? map['lastError'] as String : null,
      lastErrorAt: _readTime(map['lastErrorAt']),
    );
  }

  final TrackingState state;

  final String sessionId;

  final DateTime startedAt;

  final DateTime? lastFixAt;

  final double? lastAccuracyM;

  final DateTime? lastConfirmedAt;

  final int pending;

  final BusNeighbors? neighbors;

  final BusProgress? progress;

  final int enqueued;

  final int confirmed;

  final int discardedInaccurate;

  final int discardedInvalid;

  final int discardedNoShift;

  final int droppedOverflow;

  final int gpsRestarts;

  final String? lastError;

  final DateTime? lastErrorAt;

  TrackingStatus copyWith({
    TrackingState? state,
    DateTime? lastFixAt,
    double? lastAccuracyM,
    DateTime? lastConfirmedAt,
    int? pending,
    Object? neighbors = _unchanged,
    Object? progress = _unchanged,
    int? enqueued,
    int? confirmed,
    int? discardedInaccurate,
    int? discardedInvalid,
    int? discardedNoShift,
    int? droppedOverflow,
    int? gpsRestarts,
    String? lastError,
    DateTime? lastErrorAt,
  }) => TrackingStatus(
    state: state ?? this.state,
    sessionId: sessionId,
    startedAt: startedAt,
    lastFixAt: lastFixAt ?? this.lastFixAt,
    lastAccuracyM: lastAccuracyM ?? this.lastAccuracyM,
    lastConfirmedAt: lastConfirmedAt ?? this.lastConfirmedAt,
    pending: pending ?? this.pending,
    neighbors: identical(neighbors, _unchanged)
        ? this.neighbors
        : neighbors as BusNeighbors?,
    progress: identical(progress, _unchanged)
        ? this.progress
        : progress as BusProgress?,
    enqueued: enqueued ?? this.enqueued,
    confirmed: confirmed ?? this.confirmed,
    discardedInaccurate: discardedInaccurate ?? this.discardedInaccurate,
    discardedInvalid: discardedInvalid ?? this.discardedInvalid,
    discardedNoShift: discardedNoShift ?? this.discardedNoShift,
    droppedOverflow: droppedOverflow ?? this.droppedOverflow,
    gpsRestarts: gpsRestarts ?? this.gpsRestarts,
    lastError: lastError ?? this.lastError,
    lastErrorAt: lastErrorAt ?? this.lastErrorAt,
  );

  Map<String, Object?> toMap() => {
    'state': state.name,
    'sessionId': sessionId,
    'startedAt': startedAt.millisecondsSinceEpoch,
    'lastFixAt': lastFixAt?.millisecondsSinceEpoch,
    'lastAccuracyM': lastAccuracyM,
    'lastConfirmedAt': lastConfirmedAt?.millisecondsSinceEpoch,
    'pending': pending,
    'neighbors': neighbors?.toJson(),
    'progress': progress?.toJson(),
    'enqueued': enqueued,
    'confirmed': confirmed,
    'discardedInaccurate': discardedInaccurate,
    'discardedInvalid': discardedInvalid,
    'discardedNoShift': discardedNoShift,
    'droppedOverflow': droppedOverflow,
    'gpsRestarts': gpsRestarts,
    'lastError': lastError,
    'lastErrorAt': lastErrorAt?.millisecondsSinceEpoch,
  };
}

const Object _unchanged = _Unchanged();

final class _Unchanged {
  const _Unchanged();
}

sealed class ServiceMessage {
  const ServiceMessage();

  static ServiceMessage? fromMap(Object? data) {
    if (data is! Map || data['v'] != trackingProtocolVersion) return null;
    try {
      return switch (data['type']) {
        StatusMessage.type => StatusMessage(
          TrackingStatus.fromMap(_asObjectMap(data['status'])),
        ),
        StoppedMessage.type => switch (_enumByName(
          StopReason.values,
          data['reason'],
        )) {
          final StopReason reason => StoppedMessage(reason),
          null => null,
        },
        _ => null,
      };
    } on FormatException {
      return null;
    }
  }

  Map<String, Object?> toMap();
}

final class StatusMessage extends ServiceMessage {
  const StatusMessage(this.status);

  static const String type = 'status';

  final TrackingStatus status;

  @override
  Map<String, Object?> toMap() => {
    'type': type,
    'v': trackingProtocolVersion,
    'status': status.toMap(),
  };
}

final class StoppedMessage extends ServiceMessage {
  const StoppedMessage(this.reason);

  static const String type = 'stopped';

  final StopReason reason;

  @override
  Map<String, Object?> toMap() => {
    'type': type,
    'v': trackingProtocolVersion,
    'reason': reason.name,
  };
}

sealed class UiMessage {
  const UiMessage();

  static UiMessage? fromMap(Object? data) {
    if (data is! Map || data['v'] != trackingProtocolVersion) return null;
    return switch (data['type']) {
      RequestStatusMessage.type => const RequestStatusMessage(),
      FinishMessage.type => const FinishMessage(),
      SendNowMessage.type => const SendNowMessage(),
      _ => null,
    };
  }

  Map<String, Object?> toMap();
}

final class RequestStatusMessage extends UiMessage {
  const RequestStatusMessage();

  static const String type = 'requestStatus';

  @override
  Map<String, Object?> toMap() => {'type': type, 'v': trackingProtocolVersion};
}

final class FinishMessage extends UiMessage {
  const FinishMessage();

  static const String type = 'finish';

  @override
  Map<String, Object?> toMap() => {'type': type, 'v': trackingProtocolVersion};
}

final class SendNowMessage extends UiMessage {
  const SendNowMessage();

  static const String type = 'sendNow';

  @override
  Map<String, Object?> toMap() => {'type': type, 'v': trackingProtocolVersion};
}

T? _enumByName<T extends Enum>(List<T> values, Object? name) {
  if (name is! String) return null;
  for (final value in values) {
    if (value.name == name) return value;
  }
  return null;
}

DateTime? _readTime(Object? value) => value is int
    ? DateTime.fromMillisecondsSinceEpoch(value, isUtc: true)
    : null;

double? _readDouble(Object? value) => value is num ? value.toDouble() : null;

int _readInt(Object? value) => value is int ? value : 0;

Map<Object?, Object?> _asObjectMap(Object? value) {
  if (value is Map) return value.cast<Object?, Object?>();
  throw FormatException('Se esperaba un objeto', value);
}

T? _readJson<T>(Object? value, T Function(Map<String, Object?> json) parse) {
  if (value is! Map) return null;
  try {
    return parse(_jsonTree(value) as Map<String, Object?>);
  } on Object {
    return null;
  }
}

Object? _jsonTree(Object? value) => switch (value) {
  final Map<Object?, Object?> map => <String, Object?>{
    for (final MapEntry(:key, :value) in map.entries)
      key.toString(): _jsonTree(value),
  },
  final List<Object?> list => [for (final item in list) _jsonTree(item)],
  _ => value,
};
