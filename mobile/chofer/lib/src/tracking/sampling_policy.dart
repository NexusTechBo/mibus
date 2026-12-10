import 'dart:math';

import 'gps_source.dart';

final class SamplingConfig {
  const SamplingConfig({
    this.maxAccuracyM = 50,
    this.movingSpeedKmh = 5,
    this.movingDistanceM = 30,
    this.stoppedHeartbeat = const Duration(seconds: 30),
    this.fixesToConfirmStop = 2,
  });

  final double maxAccuracyM;

  final double movingSpeedKmh;

  final double movingDistanceM;

  final Duration stoppedHeartbeat;

  final int fixesToConfirmStop;
}

enum SamplingDecision { enqueue, skip, discardInaccurate }

final class SamplingPolicy {
  SamplingPolicy([this.config = const SamplingConfig()]);

  final SamplingConfig config;

  GpsFix? _lastEnqueued;
  bool _moving = true;
  int _fixesWithoutMovement = 0;
  bool _forceNext = false;

  bool get isMoving => _moving;

  GpsFix? get lastEnqueued => _lastEnqueued;

  SamplingDecision evaluate(GpsFix fix) {
    if (!(fix.accuracyM <= config.maxAccuracyM)) {
      return SamplingDecision.discardInaccurate;
    }
    final last = _lastEnqueued;
    if (_forceNext) {
      _forceNext = false;
      _moving = _hasMovementSignal(fix, last);
      _fixesWithoutMovement = 0;
      return _enqueue(fix);
    }
    if (last == null) {
      _moving = _hasMovementSignal(fix, null);
      _fixesWithoutMovement = 0;
      return _enqueue(fix);
    }
    if (_hasMovementSignal(fix, last)) {
      _fixesWithoutMovement = 0;
      _moving = true;
      return _enqueue(fix);
    }
    _fixesWithoutMovement++;
    if (_moving && _fixesWithoutMovement < config.fixesToConfirmStop) {
      return _enqueue(fix);
    }
    _moving = false;
    final elapsed = fix.timestamp.difference(last.timestamp);
    if (elapsed.isNegative || elapsed >= config.stoppedHeartbeat) {
      return _enqueue(fix);
    }
    return SamplingDecision.skip;
  }

  void forceNext() => _forceNext = true;

  void reset() {
    _forceNext = false;
    _lastEnqueued = null;
    _moving = true;
    _fixesWithoutMovement = 0;
  }

  SamplingDecision _enqueue(GpsFix fix) {
    _lastEnqueued = fix;
    return SamplingDecision.enqueue;
  }

  bool _hasMovementSignal(GpsFix fix, GpsFix? last) {
    final speed = fix.speedKmh;
    if (speed != null && speed >= config.movingSpeedKmh) return true;
    if (last == null) return false;
    return distanceMeters(last.lat, last.lng, fix.lat, fix.lng) >=
        max(config.movingDistanceM, fix.accuracyM);
  }
}

const double _earthRadiusM = 6371008.8;

double distanceMeters(double lat1, double lng1, double lat2, double lng2) {
  double radians(double degrees) => degrees * pi / 180;
  final dLat = radians(lat2 - lat1);
  final dLng = radians(lng2 - lng1);
  final a =
      pow(sin(dLat / 2), 2) +
      cos(radians(lat1)) * cos(radians(lat2)) * pow(sin(dLng / 2), 2);
  return 2 * _earthRadiusM * asin(min(1, sqrt(a)));
}
