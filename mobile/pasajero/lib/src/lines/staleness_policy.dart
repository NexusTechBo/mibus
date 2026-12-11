enum BusFreshness { fresh, stale, hidden }

final class StalenessPolicy {
  const StalenessPolicy({
    this.movingAfter = const Duration(seconds: 25),
    this.stoppedAfter = const Duration(seconds: 45),
    this.hideAfter = const Duration(minutes: 2),
    this.movingSpeedKmh = 5,
  });

  final Duration movingAfter;

  final Duration stoppedAfter;

  final Duration hideAfter;

  final double movingSpeedKmh;

  BusFreshness classify({required Duration sinceUpdate, double? speedKmh}) {
    if (sinceUpdate > hideAfter) return BusFreshness.hidden;
    final moving = speedKmh != null && speedKmh >= movingSpeedKmh;
    final limit = moving ? movingAfter : stoppedAfter;
    return sinceUpdate > limit ? BusFreshness.stale : BusFreshness.fresh;
  }
}
