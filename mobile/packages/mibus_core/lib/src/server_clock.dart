import 'dart:io';

final class ClockSample {
  const ClockSample({required this.offset, required this.roundTrip});

  final Duration offset;

  final Duration roundTrip;
}

ClockSample? clockSampleFromDateHeader(
  String? dateHeader, {
  required DateTime sentAt,
  required DateTime receivedAt,
}) {
  if (dateHeader == null) return null;
  final DateTime serverDate;
  try {
    serverDate = HttpDate.parse(dateHeader).toUtc();
  } on Exception {
    return null;
  }
  final sent = sentAt.toUtc();
  final received = receivedAt.toUtc();
  final roundTrip = received.difference(sent);
  if (roundTrip.isNegative) return null;
  final midpoint = sent.add(roundTrip ~/ 2);
  final serverMidSecond = serverDate.add(const Duration(milliseconds: 500));
  return ClockSample(
    offset: serverMidSecond.difference(midpoint),
    roundTrip: roundTrip,
  );
}

final class ServerClock {
  ServerClock({
    DateTime Function()? deviceNow,
    Duration Function()? monotonicNow,
    this.maxRoundTrip = const Duration(seconds: 5),
    this.maxSampleAge = const Duration(minutes: 10),
    this.maxClockJump = const Duration(seconds: 2),
  }) : _deviceNow = deviceNow ?? DateTime.now,
       _monotonicNow = monotonicNow ?? _stopwatchElapsed();

  final DateTime Function() _deviceNow;
  final Duration Function() _monotonicNow;

  final Duration maxRoundTrip;

  final Duration maxSampleAge;

  final Duration maxClockJump;

  ClockSample? _sample;
  DateTime? _sampledAtDevice;
  Duration? _sampledAtMonotonic;

  bool get isSynced => _sample != null;

  Duration get offset => _sample?.offset ?? Duration.zero;

  Duration? get roundTrip => _sample?.roundTrip;

  bool get isFresh {
    final sampledAtDevice = _sampledAtDevice;
    final sampledAtMonotonic = _sampledAtMonotonic;
    if (sampledAtDevice == null || sampledAtMonotonic == null) return false;
    final monotonicAge = _monotonicNow() - sampledAtMonotonic;
    final deviceAge = _deviceNow().toUtc().difference(sampledAtDevice);
    return monotonicAge <= maxSampleAge &&
        (deviceAge - monotonicAge).abs() <= maxClockJump;
  }

  DateTime now() => _deviceNow().toUtc().add(offset);

  Duration ageOf(DateTime serverInstant) {
    final age = now().difference(serverInstant.toUtc());
    return age.isNegative ? Duration.zero : age;
  }

  bool recordDateHeader(
    String? dateHeader, {
    required DateTime sentAt,
    required DateTime receivedAt,
  }) {
    final sample = clockSampleFromDateHeader(
      dateHeader,
      sentAt: sentAt,
      receivedAt: receivedAt,
    );
    if (sample == null) return false;
    final current = _sample;
    if (current != null) {
      if (sample.roundTrip > maxRoundTrip) return false;
      if (isFresh && sample.roundTrip > current.roundTrip) return false;
    }
    _sample = sample;
    _sampledAtDevice = _deviceNow().toUtc();
    _sampledAtMonotonic = _monotonicNow();
    return true;
  }
}

Duration Function() _stopwatchElapsed() {
  final stopwatch = Stopwatch()..start();
  return () => stopwatch.elapsed;
}
