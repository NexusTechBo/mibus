final class FrequencySample {
  const FrequencySample({
    required this.direction,
    this.routeId,
    this.progressM,
    this.avgSpeedKmh,
    this.speedKmh,
  });

  final String direction;

  final String? routeId;

  final int? progressM;

  final double? avgSpeedKmh;

  final double? speedKmh;
}

final class FrequencyEstimator {
  const FrequencyEstimator({
    this.minSpeedKmh = 10,
    this.maxSpeedKmh = 60,
    this.minBusesPerGroup = 3,
  });

  final double minSpeedKmh;

  final double maxSpeedKmh;

  final int minBusesPerGroup;

  double speedKmhFor(FrequencySample sample) =>
      (sample.avgSpeedKmh ?? sample.speedKmh ?? minSpeedKmh)
          .clamp(minSpeedKmh, maxSpeedKmh)
          .toDouble();

  Duration? estimate(Iterable<FrequencySample> samples) {
    final groups = <(String, String), List<FrequencySample>>{};
    for (final sample in samples) {
      final routeId = sample.routeId;
      if (routeId == null || sample.progressM == null) continue;
      groups.putIfAbsent((sample.direction, routeId), () => []).add(sample);
    }
    final gaps = <double>[];
    for (final group in groups.values) {
      if (group.length < minBusesPerGroup) continue;
      group.sort((a, b) => a.progressM!.compareTo(b.progressM!));
      for (var i = 0; i + 1 < group.length; i++) {
        final behind = group[i];
        final ahead = group[i + 1];
        final gapM = ahead.progressM! - behind.progressM!;
        gaps.add(gapM / (speedKmhFor(behind) / 3.6));
      }
    }
    if (gaps.isEmpty) return null;
    gaps.sort();
    final middle = gaps.length ~/ 2;
    final median = gaps.length.isOdd
        ? gaps[middle]
        : (gaps[middle - 1] + gaps[middle]) / 2;
    return Duration(seconds: median.round());
  }
}

String formatFrequency(Duration? headway) {
  if (headway == null) return '—';
  final minutes = (headway.inSeconds / 60).round();
  return 'cada ~${minutes < 1 ? 1 : minutes} min aprox.';
}
