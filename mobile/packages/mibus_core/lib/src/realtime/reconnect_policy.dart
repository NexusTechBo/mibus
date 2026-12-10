final class ReconnectPolicy {
  const ReconnectPolicy({
    this.initialDelays = defaultInitialDelays,
    this.steadyDelay = const Duration(seconds: 30),
  });

  static const List<Duration> defaultInitialDelays = [
    Duration(seconds: 1),
    Duration(seconds: 2),
    Duration(seconds: 5),
    Duration(seconds: 10),
    Duration(seconds: 20),
    Duration(seconds: 30),
  ];

  final List<Duration> initialDelays;

  final Duration steadyDelay;

  Duration delayFor(int attempt) {
    if (attempt < 0) {
      throw RangeError.range(attempt, 0, null, 'attempt');
    }
    return attempt < initialDelays.length
        ? initialDelays[attempt]
        : steadyDelay;
  }
}
