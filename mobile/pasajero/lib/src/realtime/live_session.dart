import 'dart:async';

import 'package:mibus_core/mibus_core.dart';

final class LiveSession {
  LiveSession(
    this.feed, {
    this.backgroundGrace = const Duration(seconds: 30),
    this.idleGrace = const Duration(seconds: 30),
    this.resumeDelay = const Duration(seconds: 1),
    this.joinRetryDelays = const [
      Duration(seconds: 2),
      Duration(seconds: 5),
      Duration(seconds: 10),
      Duration(seconds: 30),
    ],
  }) {
    _subscriptions = [
      feed.joinFailures.listen(_onJoinFailure),
      feed.snapshots.listen(
        (snapshot) => _clearRetry((snapshot.lineId, snapshot.direction)),
      ),
    ];
  }

  final LiveFeed feed;

  final Duration backgroundGrace;

  final Duration idleGrace;

  final Duration resumeDelay;

  final List<Duration> joinRetryDelays;

  late final List<StreamSubscription<Object?>> _subscriptions;
  final Map<(String, Direction), int> _joinAttempts = {};
  final Map<(String, Direction), Timer> _joinRetries = {};

  final Map<(String, Direction), int> _references = {};
  bool _visible = true;
  bool _paused = false;
  bool _disposed = false;
  Timer? _disconnectTimer;
  Timer? _resumeTimer;

  bool get visible => _visible;

  bool get paused => _paused;

  Set<(String, Direction)> get lines => _references.keys.toSet();

  Future<void> join(String lineId, Direction direction) async {
    if (_disposed) return;
    final key = (lineId, direction);
    final count = _references[key] ?? 0;
    _references[key] = count + 1;
    if (count == 0) await _guard(() => feed.joinLine(lineId, direction));
    _update();
  }

  Future<void> leave(String lineId, Direction direction) async {
    if (_disposed) return;
    final key = (lineId, direction);
    final count = _references[key];
    if (count == null) return;
    if (count > 1) {
      _references[key] = count - 1;
      return;
    }
    _references.remove(key);
    _clearRetry(key);
    await _guard(() => feed.leaveLine(lineId, direction));
    _update();
  }

  void setVisible(bool visible) {
    if (_disposed || _visible == visible) return;
    _visible = visible;
    _update();
  }

  void dispose() {
    _disposed = true;
    _disconnectTimer?.cancel();
    _resumeTimer?.cancel();
    for (final timer in _joinRetries.values) {
      timer.cancel();
    }
    _joinRetries.clear();
    for (final subscription in _subscriptions) {
      unawaited(subscription.cancel());
    }
  }

  void _onJoinFailure(JoinFailure failure) {
    final key = (failure.lineId, failure.direction);
    if (_disposed || !_references.containsKey(key)) return;
    final attempt = _joinAttempts[key] ?? 0;
    _joinAttempts[key] = attempt + 1;
    final delay =
        joinRetryDelays[attempt < joinRetryDelays.length
            ? attempt
            : joinRetryDelays.length - 1];
    _joinRetries[key]?.cancel();
    _joinRetries[key] = Timer(delay, () {
      _joinRetries.remove(key);
      if (_disposed || !_references.containsKey(key)) return;
      if (feed.status != LiveFeedStatus.connected) return;
      unawaited(_guard(() => feed.joinLine(key.$1, key.$2)));
    });
  }

  void _clearRetry((String, Direction) key) {
    _joinAttempts.remove(key);
    _joinRetries.remove(key)?.cancel();
  }

  void _update() {
    if (_disposed) return;
    final wanted = _references.isNotEmpty;
    if (wanted && _visible) {
      _disconnectTimer?.cancel();
      _disconnectTimer = null;
      if (feed.status != LiveFeedStatus.disconnected) return;
      if (!_paused) {
        unawaited(_guard(feed.connect));
        return;
      }
      _resumeTimer ??= Timer(resumeDelay, () {
        _resumeTimer = null;
        if (_disposed || _references.isEmpty || !_visible) return;
        _paused = false;
        unawaited(_guard(feed.reconnectNow));
      });
      return;
    }
    _resumeTimer?.cancel();
    _resumeTimer = null;
    if (feed.status == LiveFeedStatus.disconnected) return;
    _disconnectTimer ??= Timer(wanted ? backgroundGrace : idleGrace, () {
      _disconnectTimer = null;
      if (_disposed) return;
      _paused = _references.isNotEmpty;
      unawaited(_guard(feed.disconnect));
    });
  }

  Future<void> _guard(Future<void> Function() action) async {
    try {
      await action();
    } on Exception {
      return;
    }
  }
}
