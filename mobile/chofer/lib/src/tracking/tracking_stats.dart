/// Counters of a tracking session, shown on the proof of concept screen.
///
/// Travels from the service isolate to the UI as a map of primitives
/// ([toMap] and [fromMap]), the only kind of data
/// `FlutterForegroundTask.sendDataToMain` accepts.
final class TrackingStats {
  /// Creates a snapshot of the counters.
  const TrackingStats({
    required this.sessionId,
    required this.transport,
    required this.startedAt,
    this.sent = 0,
    this.confirmed = 0,
    this.pending = 0,
    this.errors = 0,
    this.rejected = 0,
    this.discardedInaccurate = 0,
    this.droppedOverflow = 0,
    this.gpsRestarts = 0,
    this.lastFixAt,
    this.lastError,
    this.lastErrorAt,
    this.csvPath,
  });

  /// Rebuilds the counters from [toMap].
  ///
  /// Throws a [FormatException] if [map] is not a stats message.
  factory TrackingStats.fromMap(Map<Object?, Object?> map) {
    T read<T>(String key) {
      final value = map[key];
      if (value is T) return value;
      throw FormatException('TrackingStats: campo "$key" inválido', value);
    }

    DateTime? readTime(String key) {
      final value = read<int?>(key);
      return value == null
          ? null
          : DateTime.fromMillisecondsSinceEpoch(value, isUtc: true);
    }

    return TrackingStats(
      sessionId: read<String>('sessionId'),
      transport: read<String>('transport'),
      startedAt: readTime('startedAt')!,
      sent: read<int>('sent'),
      confirmed: read<int>('confirmed'),
      pending: read<int>('pending'),
      errors: read<int>('errors'),
      rejected: read<int>('rejected'),
      discardedInaccurate: read<int>('discardedInaccurate'),
      droppedOverflow: read<int>('droppedOverflow'),
      gpsRestarts: read<int>('gpsRestarts'),
      lastFixAt: readTime('lastFixAt'),
      lastError: read<String?>('lastError'),
      lastErrorAt: readTime('lastErrorAt'),
      csvPath: read<String?>('csvPath'),
    );
  }

  /// The id of the tracking session (one per service start).
  final String sessionId;

  /// The transport name (`HTTP` or `SignalR`).
  final String transport;

  /// When the session started, in UTC.
  final DateTime startedAt;

  /// Positions included in send attempts, counting resends.
  final int sent;

  /// Positions confirmed by the server and removed from the queue.
  final int confirmed;

  /// Positions waiting in the queue.
  final int pending;

  /// Failed send attempts, including rejected batches.
  final int errors;

  /// Positions discarded because the server rejected their batch as
  /// invalid (HTTP 400 or a hub validation error).
  final int rejected;

  /// GPS readings discarded for accuracy worse than 50 m.
  final int discardedInaccurate;

  /// Positions dropped because the queue was full.
  final int droppedOverflow;

  /// Times the GPS stream was restarted after an error or a stall.
  final int gpsRestarts;

  /// When the last accepted GPS reading was taken, in UTC.
  final DateTime? lastFixAt;

  /// The last error (send or GPS), in Spanish.
  final String? lastError;

  /// When [lastError] happened, in UTC.
  final DateTime? lastErrorAt;

  /// Where the session's CSV file is, for `adb pull`.
  final String? csvPath;

  /// The marker of a stats message in [toMap].
  static const String messageType = 'stats';

  /// Whether [data] received from the service is a stats message.
  static bool isStatsMessage(Object? data) =>
      data is Map && data['type'] == messageType;

  /// Returns a copy with the given fields replaced.
  TrackingStats copyWith({
    int? sent,
    int? confirmed,
    int? pending,
    int? errors,
    int? rejected,
    int? discardedInaccurate,
    int? droppedOverflow,
    int? gpsRestarts,
    DateTime? lastFixAt,
    String? lastError,
    DateTime? lastErrorAt,
    String? csvPath,
  }) => TrackingStats(
    sessionId: sessionId,
    transport: transport,
    startedAt: startedAt,
    sent: sent ?? this.sent,
    confirmed: confirmed ?? this.confirmed,
    pending: pending ?? this.pending,
    errors: errors ?? this.errors,
    rejected: rejected ?? this.rejected,
    discardedInaccurate: discardedInaccurate ?? this.discardedInaccurate,
    droppedOverflow: droppedOverflow ?? this.droppedOverflow,
    gpsRestarts: gpsRestarts ?? this.gpsRestarts,
    lastFixAt: lastFixAt ?? this.lastFixAt,
    lastError: lastError ?? this.lastError,
    lastErrorAt: lastErrorAt ?? this.lastErrorAt,
    csvPath: csvPath ?? this.csvPath,
  );

  /// The counters as a map of primitives.
  Map<String, Object?> toMap() => {
    'type': messageType,
    'sessionId': sessionId,
    'transport': transport,
    'startedAt': startedAt.millisecondsSinceEpoch,
    'sent': sent,
    'confirmed': confirmed,
    'pending': pending,
    'errors': errors,
    'rejected': rejected,
    'discardedInaccurate': discardedInaccurate,
    'droppedOverflow': droppedOverflow,
    'gpsRestarts': gpsRestarts,
    'lastFixAt': lastFixAt?.millisecondsSinceEpoch,
    'lastError': lastError,
    'lastErrorAt': lastErrorAt?.millisecondsSinceEpoch,
    'csvPath': csvPath,
  };
}

/// The text of the persistent notification, for example
/// `Última posición hace 4 s · Pendientes: 0`.
String trackingNotificationText(TrackingStats stats, DateTime now) {
  final lastFixAt = stats.lastFixAt;
  final fix = lastFixAt == null
      ? 'Esperando GPS'
      : 'Última posición hace ${_secondsSince(lastFixAt, now)} s';
  return '$fix · Pendientes: ${stats.pending}';
}

int _secondsSince(DateTime instant, DateTime now) {
  final seconds = now.difference(instant).inSeconds;
  return seconds < 0 ? 0 : seconds;
}
