final class TrackingStats {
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

  final String sessionId;

  final String transport;

  final DateTime startedAt;

  final int sent;

  final int confirmed;

  final int pending;

  final int errors;

  final int rejected;

  final int discardedInaccurate;

  final int droppedOverflow;

  final int gpsRestarts;

  final DateTime? lastFixAt;

  final String? lastError;

  final DateTime? lastErrorAt;

  final String? csvPath;

  static const String messageType = 'stats';

  static bool isStatsMessage(Object? data) =>
      data is Map && data['type'] == messageType;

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
