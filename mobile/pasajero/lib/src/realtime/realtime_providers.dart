import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/mibus_core.dart';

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
