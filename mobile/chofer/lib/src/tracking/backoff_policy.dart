import 'dart:math';

final class BackoffPolicy {
  const BackoffPolicy({
    this.minDelay = const Duration(seconds: 2),
    this.maxDelay = const Duration(seconds: 30),
    this.jitter = 0.2,
  });

  final Duration minDelay;

  final Duration maxDelay;

  final double jitter;

  Duration delayFor(int failures, Random random) {
    if (failures < 1) throw RangeError.range(failures, 1, null, 'failures');
    final minMs = minDelay.inMilliseconds;
    final maxMs = maxDelay.inMilliseconds;
    final exponent = min(failures - 1, 20);
    final base = min(minMs * (1 << exponent), maxMs);
    final factor = 1 + jitter * (random.nextDouble() * 2 - 1);
    final withJitter = (base * factor).round().clamp(minMs, maxMs);
    return Duration(milliseconds: withJitter);
  }
}
