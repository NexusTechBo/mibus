import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/mibus_core.dart';

import '../alerts/arrival_alert_store.dart';
import '../api/public_api.dart';
import '../app/activity.dart';
import '../app/routes.dart';
import '../realtime/realtime_providers.dart';
import 'live_line_state.dart';
import 'staleness_policy.dart';

typedef LineKey = ({String lineId, Direction direction});

final class LiveBusView {
  const LiveBusView({
    required this.bus,
    required this.sinceUpdate,
    required this.stale,
  });

  final LiveBus bus;

  final Duration sinceUpdate;

  final bool stale;
}

final class LiveLineView {
  const LiveLineView({
    required this.buses,
    required this.status,
    required this.hasSnapshot,
    required this.connectionEpoch,
    this.joinFailed = false,
  });

  static const LiveLineView initial = LiveLineView(
    buses: [],
    status: LiveFeedStatus.disconnected,
    hasSnapshot: false,
    connectionEpoch: 0,
  );

  final bool joinFailed;

  final List<LiveBusView> buses;

  final LiveFeedStatus status;

  final bool hasSnapshot;

  final int connectionEpoch;

  bool get connected => status == LiveFeedStatus.connected;

  LiveBusView? busById(String busId) {
    for (final view in buses) {
      if (view.bus.busId == busId) return view;
    }
    return null;
  }
}

final stalenessPolicyProvider = Provider<StalenessPolicy>(
  (ref) => const StalenessPolicy(),
);

final lineOnScreenProvider = Provider.autoDispose.family<bool, String>(
  (ref, lineId) => AppRoutes.showsLine(ref.watch(currentPathProvider), lineId),
);

final lineWantedProvider = Provider.autoDispose.family<bool, LineKey>(
  (ref, key) =>
      ref.watch(lineOnScreenProvider(key.lineId)) ||
      ref.watch(arrivalAlertProvider.select((alert) => alert?.key == key)),
);

final liveLineProvider = NotifierProvider.autoDispose
    .family<LiveLineController, LiveLineView, LineKey>(LiveLineController.new);

final class LiveLineController extends Notifier<LiveLineView> {
  LiveLineController(this.key);

  static const Duration tick = Duration(seconds: 5);

  final LineKey key;

  LiveLineState _line = LiveLineState.empty;
  int _epoch = 0;
  bool _joined = false;
  bool _joinFailed = false;

  @override
  LiveLineView build() {
    final session = ref.watch(liveSessionProvider);
    final feed = session.feed;
    final monotonic = ref.watch(monotonicClockProvider);
    final serverClock = ref.watch(serverClockProvider);
    _line = LiveLineState.empty;
    _epoch = 0;
    _joined = false;
    _joinFailed = false;
    var status = feed.status;
    var wasConnected = status == LiveFeedStatus.connected;

    bool mine(String lineId, Direction direction) =>
        lineId == key.lineId && direction == key.direction;

    void apply(LiveLineState next) {
      if (identical(next, _line)) return;
      _line = next;
      _emit(status);
    }

    final subscriptions = <StreamSubscription<Object?>>[
      feed.joinFailures.listen((failure) {
        if (!mine(failure.lineId, failure.direction) || _joinFailed) return;
        _joinFailed = true;
        _emit(status);
      }),
      feed.snapshots.listen((snapshot) {
        if (!mine(snapshot.lineId, snapshot.direction)) return;
        final recovered = _joinFailed;
        _joinFailed = false;
        apply(
          _line.applySnapshot(
            snapshot.buses,
            receivedAt: monotonic(),
            ageOf: serverClock.ageOf,
          ),
        );
        if (recovered) _emit(status);
      }),
      feed.lineBusMoved.listen((event) {
        if (!mine(event.lineId, event.direction)) return;
        apply(
          _line.applyLineBusMoved(
            event.bus,
            receivedAt: monotonic(),
            ageOf: serverClock.ageOf,
          ),
        );
      }),
      feed.busMoved.listen((event) {
        if (!mine(event.lineId, event.direction)) return;
        apply(
          _line.applyBusMoved(
            event,
            receivedAt: monotonic(),
            ageOf: serverClock.ageOf,
          ),
        );
      }),
      feed.busRemoved.listen((event) {
        if (!mine(event.lineId, event.direction)) return;
        apply(_line.remove(event.busId));
      }),
      feed.statusChanges.listen((next) {
        if (next == LiveFeedStatus.connected && status != next) {
          if (wasConnected) _epoch++;
          wasConnected = true;
        }
        status = next;
        _emit(status);
      }),
    ];

    Timer? ticker;
    void updateTicker() {
      final run = _joined && ref.read(appVisibleProvider);
      if (!run) {
        ticker?.cancel();
        ticker = null;
        return;
      }
      ticker ??= Timer.periodic(tick, (_) => _emit(status));
    }

    void setJoined(bool joined) {
      if (joined == _joined) return;
      _joined = joined;
      if (joined) {
        unawaited(session.join(key.lineId, key.direction));
      } else {
        unawaited(session.leave(key.lineId, key.direction));
      }
      updateTicker();
    }

    ref.listen(
      lineWantedProvider(key),
      (_, wanted) => setJoined(wanted),
      fireImmediately: true,
    );
    ref.listen(appVisibleProvider, (_, visible) {
      updateTicker();
      if (visible) _emit(status);
    });
    ref.onDispose(() {
      ticker?.cancel();
      for (final subscription in subscriptions) {
        unawaited(subscription.cancel());
      }
      if (_joined) unawaited(session.leave(key.lineId, key.direction));
      _joined = false;
    });
    return _view(status);
  }

  void _emit(LiveFeedStatus status) {
    if (!ref.mounted) return;
    state = _view(status);
  }

  LiveLineView _view(LiveFeedStatus status) {
    final now = ref.read(monotonicClockProvider)();
    final policy = ref.read(stalenessPolicyProvider);
    final connected = status == LiveFeedStatus.connected;
    final buses = <LiveBusView>[];
    for (final bus in _line.buses.values) {
      final sinceUpdate = now - bus.updatedAt;
      final freshness = policy.classify(
        sinceUpdate: sinceUpdate,
        speedKmh: bus.speedKmh,
      );
      if (freshness == BusFreshness.hidden) continue;
      buses.add(
        LiveBusView(
          bus: bus,
          sinceUpdate: sinceUpdate.isNegative ? Duration.zero : sinceUpdate,
          stale: !connected || freshness == BusFreshness.stale,
        ),
      );
    }
    buses.sort(
      (a, b) => (b.bus.progressM ?? -1).compareTo(a.bus.progressM ?? -1),
    );
    return LiveLineView(
      buses: List.unmodifiable(buses),
      status: status,
      hasSnapshot: _line.hasSnapshot,
      connectionEpoch: _epoch,
      joinFailed: _joinFailed,
    );
  }
}
