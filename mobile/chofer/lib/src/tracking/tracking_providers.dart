import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'tracking_bridge.dart';

final trackingBridgeProvider = Provider<TrackingBridge>((ref) {
  final bridge = ForegroundTrackingBridge();
  ref.onDispose(bridge.dispose);
  return bridge;
});
