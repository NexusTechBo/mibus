import 'dart:math';

/// Exponential backoff with jitter for resending positions.
///
/// The base delay doubles after each consecutive failure, from [minDelay]
/// up to [maxDelay], and is then moved randomly by up to ±[jitter] so many
/// phones that lost signal together do not retry at the same instant. The
/// result always stays within [minDelay] and [maxDelay].
final class BackoffPolicy {
  /// Creates a policy; the default is 2 to 30 seconds with ±20 % jitter.
  const BackoffPolicy({
    this.minDelay = const Duration(seconds: 2),
    this.maxDelay = const Duration(seconds: 30),
    this.jitter = 0.2,
  });

  /// The delay after the first failure, before jitter.
  final Duration minDelay;

  /// The longest delay.
  final Duration maxDelay;

  /// The maximum relative random change of a delay (0.2 = ±20 %).
  final double jitter;

  /// The delay after [failures] consecutive failures (1 or more).
  ///
  /// [random] provides the jitter; pass a seeded one in tests.
  Duration delayFor(int failures, Random random) {
    if (failures < 1) throw RangeError.range(failures, 1, null, 'failures');
    final minMs = minDelay.inMilliseconds;
    final maxMs = maxDelay.inMilliseconds;
    // Cap the exponent so the shift cannot overflow on long outages.
    final exponent = min(failures - 1, 20);
    final base = min(minMs * (1 << exponent), maxMs);
    final factor = 1 + jitter * (random.nextDouble() * 2 - 1);
    final withJitter = (base * factor).round().clamp(minMs, maxMs);
    return Duration(milliseconds: withJitter);
  }
}
