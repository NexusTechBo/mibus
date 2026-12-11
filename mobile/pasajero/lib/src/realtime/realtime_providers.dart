import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/mibus_core.dart';

import '../app/activity.dart';
import 'live_session.dart';

const Duration passengerServerTimeout = Duration(seconds: 20);

const Duration passengerKeepAliveInterval = Duration(seconds: 15);

typedef LiveFeedFactory = LiveFeed Function();

final liveFeedFactoryProvider = Provider<LiveFeedFactory>(
  (ref) =>
      () => SignalRLiveFeed.forBackend(
        mibusApiBaseUri,
        serverTimeout: passengerServerTimeout,
        keepAliveInterval: passengerKeepAliveInterval,
      ),
);

final liveFeedProvider = Provider<LiveFeed>((ref) {
  final feed = ref.watch(liveFeedFactoryProvider)();
  ref.onDispose(feed.dispose);
  return feed;
});

final liveSessionProvider = Provider<LiveSession>((ref) {
  final session = LiveSession(ref.watch(liveFeedProvider));
  ref.listen(
    appVisibleProvider,
    (_, visible) => session.setVisible(visible),
    fireImmediately: true,
  );
  ref.onDispose(session.dispose);
  return session;
});
