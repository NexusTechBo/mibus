/// Delays between reconnection attempts of a real-time receiver.
///
/// The default follows `docs/02-arquitectura.md`: attempts at 0, 2, 5, 10,
/// 20 and 30 seconds, and then every 30 seconds while the app is visible.
final class ReconnectPolicy {
  /// Creates a policy that waits [initialDelays] for the first attempts and
  /// [steadyDelay] for every attempt after them.
  const ReconnectPolicy({
    this.initialDelays = defaultInitialDelays,
    this.steadyDelay = const Duration(seconds: 30),
  });

  /// The delays of the first attempts in the default policy.
  static const List<Duration> defaultInitialDelays = [
    Duration.zero,
    Duration(seconds: 2),
    Duration(seconds: 5),
    Duration(seconds: 10),
    Duration(seconds: 20),
    Duration(seconds: 30),
  ];

  /// The delays of the first attempts, in order.
  final List<Duration> initialDelays;

  /// The delay of every attempt after [initialDelays] run out.
  final Duration steadyDelay;

  /// The delay before the attempt number [attempt], counting from 0.
  ///
  /// Never returns `null`: the receiver keeps retrying until it is told to
  /// disconnect.
  Duration delayFor(int attempt) {
    if (attempt < 0) {
      throw RangeError.range(attempt, 0, null, 'attempt');
    }
    return attempt < initialDelays.length
        ? initialDelays[attempt]
        : steadyDelay;
  }
}
