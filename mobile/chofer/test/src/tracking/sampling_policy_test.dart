import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/gps_source.dart';
import 'package:mibus_chofer/src/tracking/sampling_policy.dart';

const _lat = -17.3935;
const _lng = -66.157;
const _metersPerDegreeLat = 111195.0;

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

GpsFix _fix({
  int atSeconds = 0,
  double northM = 0,
  double accuracyM = 8,
  double? speedKmh,
}) => GpsFix(
  lat: _lat + northM / _metersPerDegreeLat,
  lng: _lng,
  accuracyM: accuracyM,
  speedKmh: speedKmh,
  timestamp: _t0.add(Duration(seconds: atSeconds)),
);

void main() {
  late SamplingPolicy policy;

  setUp(() => policy = SamplingPolicy());

  group('SamplingPolicy first fix', () {
    test('always enqueues the first fix of the session', () {
      expect(policy.evaluate(_fix()), SamplingDecision.enqueue);
      expect(policy.lastEnqueued, isNotNull);
    });

    test('starts stopped when the first fix has no speed', () {
      policy.evaluate(_fix());

      expect(policy.isMoving, isFalse);
    });

    test('starts moving when the first fix is fast', () {
      policy.evaluate(_fix(speedKmh: 30));

      expect(policy.isMoving, isTrue);
    });
  });

  group('SamplingPolicy moving', () {
    test('enqueues every fix at 5 km/h or more', () {
      final decisions = [
        for (var i = 0; i < 6; i++)
          policy.evaluate(_fix(atSeconds: 5 * i, speedKmh: 5)),
      ];

      expect(decisions, everyElement(SamplingDecision.enqueue));
      expect(policy.isMoving, isTrue);
    });

    test('enqueues a fix 30 m or more away even without speed', () {
      policy.evaluate(_fix());

      expect(
        policy.evaluate(_fix(atSeconds: 5, northM: 31)),
        SamplingDecision.enqueue,
      );
      expect(policy.isMoving, isTrue);
    });

    test('raises the distance threshold to the accuracy of the fix', () {
      policy.evaluate(_fix());

      expect(
        policy.evaluate(_fix(atSeconds: 5, northM: 35, accuracyM: 45)),
        SamplingDecision.skip,
      );
      expect(policy.isMoving, isFalse);
      expect(
        policy.evaluate(_fix(atSeconds: 10, northM: 46, accuracyM: 45)),
        SamplingDecision.enqueue,
      );
      expect(policy.isMoving, isTrue);
    });

    test('measures the distance from the last enqueued fix', () {
      policy.evaluate(_fix());

      expect(
        policy.evaluate(_fix(atSeconds: 5, northM: 12)),
        SamplingDecision.skip,
      );
      expect(
        policy.evaluate(_fix(atSeconds: 10, northM: 24)),
        SamplingDecision.skip,
      );
      expect(
        policy.evaluate(_fix(atSeconds: 15, northM: 36)),
        SamplingDecision.enqueue,
      );
    });

    test('a slow speed below 5 km/h is not movement on its own', () {
      policy.evaluate(_fix());

      expect(
        policy.evaluate(_fix(atSeconds: 5, speedKmh: 4.9)),
        SamplingDecision.skip,
      );
    });
  });

  group('SamplingPolicy stopped', () {
    test('sends one heartbeat every 30 s while stopped', () {
      final decisions = {
        for (var s = 0; s <= 65; s += 5) s: policy.evaluate(_fix(atSeconds: s)),
      };

      expect(
        [
          for (final MapEntry(:key, :value) in decisions.entries)
            if (value == SamplingDecision.enqueue) key,
        ],
        [0, 30, 60],
      );
      expect(policy.isMoving, isFalse);
    });

    test('needs two fixes without movement to consider the bus stopped', () {
      expect(policy.evaluate(_fix(speedKmh: 25)), SamplingDecision.enqueue);
      expect(policy.evaluate(_fix(atSeconds: 5)), SamplingDecision.enqueue);
      expect(policy.isMoving, isTrue);
      expect(policy.evaluate(_fix(atSeconds: 10)), SamplingDecision.skip);
      expect(policy.isMoving, isFalse);
    });

    test('counts the heartbeat from the last enqueued fix', () {
      policy.evaluate(_fix(speedKmh: 25));
      policy.evaluate(_fix(atSeconds: 5));

      expect(policy.evaluate(_fix(atSeconds: 30)), SamplingDecision.skip);
      expect(policy.evaluate(_fix(atSeconds: 35)), SamplingDecision.enqueue);
    });

    test('enqueues when the GPS clock goes back', () {
      policy.evaluate(_fix(atSeconds: 60));
      policy.evaluate(_fix(atSeconds: 65));

      expect(policy.evaluate(_fix(atSeconds: 10)), SamplingDecision.enqueue);
    });

    test('uses the configured thresholds', () {
      policy = SamplingPolicy(
        const SamplingConfig(stoppedHeartbeat: Duration(seconds: 10)),
      );

      final enqueued = [
        for (var s = 0; s <= 20; s += 5)
          if (policy.evaluate(_fix(atSeconds: s)) == SamplingDecision.enqueue)
            s,
      ];

      expect(enqueued, [0, 10, 20]);
    });
  });

  group('SamplingPolicy from stopped to moving', () {
    test('enqueues the first moving fix right away', () {
      policy.evaluate(_fix());
      policy.evaluate(_fix(atSeconds: 5));
      expect(policy.isMoving, isFalse);

      expect(
        policy.evaluate(_fix(atSeconds: 10, speedKmh: 12)),
        SamplingDecision.enqueue,
      );
      expect(policy.isMoving, isTrue);
    });

    test('enqueues when the bus leaves by distance before the heartbeat', () {
      policy.evaluate(_fix());
      policy.evaluate(_fix(atSeconds: 5));

      expect(
        policy.evaluate(_fix(atSeconds: 10, northM: 40)),
        SamplingDecision.enqueue,
      );
      expect(policy.isMoving, isTrue);
    });

    test('a single slow fix after moving again is still enqueued', () {
      policy.evaluate(_fix());
      policy.evaluate(_fix(atSeconds: 5));
      policy.evaluate(_fix(atSeconds: 10, speedKmh: 20));

      expect(policy.evaluate(_fix(atSeconds: 15)), SamplingDecision.enqueue);
      expect(policy.evaluate(_fix(atSeconds: 20)), SamplingDecision.skip);
    });
  });

  group('SamplingPolicy accuracy', () {
    test('discards a fix worse than 50 m', () {
      expect(
        policy.evaluate(_fix(accuracyM: 50.1)),
        SamplingDecision.discardInaccurate,
      );
      expect(policy.lastEnqueued, isNull);
    });

    test('accepts a fix of exactly 50 m', () {
      expect(policy.evaluate(_fix(accuracyM: 50)), SamplingDecision.enqueue);
    });

    test('discards a NaN accuracy', () {
      expect(
        policy.evaluate(_fix(accuracyM: double.nan)),
        SamplingDecision.discardInaccurate,
      );
    });

    test('discards inaccurate fixes even when moving fast', () {
      policy.evaluate(_fix(speedKmh: 40));

      expect(
        policy.evaluate(_fix(atSeconds: 5, speedKmh: 40, accuracyM: 120)),
        SamplingDecision.discardInaccurate,
      );
    });

    test('an inaccurate fix does not move the reference point', () {
      policy.evaluate(_fix());
      policy.evaluate(_fix(atSeconds: 5, northM: 500, accuracyM: 900));

      expect(policy.lastEnqueued!.timestamp, _t0);
      expect(
        policy.evaluate(_fix(atSeconds: 10, northM: 5)),
        SamplingDecision.skip,
      );
    });
  });

  test('forceNext enqueues the next accurate fix while stopped', () {
    policy.evaluate(_fix());
    expect(policy.evaluate(_fix(atSeconds: 5)), SamplingDecision.skip);

    policy.forceNext();

    expect(
      policy.evaluate(_fix(atSeconds: 10, accuracyM: 80)),
      SamplingDecision.discardInaccurate,
    );
    expect(policy.evaluate(_fix(atSeconds: 15)), SamplingDecision.enqueue);
    expect(
      policy.lastEnqueued?.timestamp,
      _t0.add(const Duration(seconds: 15)),
    );
    expect(policy.evaluate(_fix(atSeconds: 20)), SamplingDecision.skip);
  });

  test('reset clears a pending forceNext', () {
    policy
      ..evaluate(_fix())
      ..forceNext()
      ..reset()
      ..evaluate(_fix(atSeconds: 5));

    expect(policy.evaluate(_fix(atSeconds: 10)), SamplingDecision.skip);
  });

  test('reset makes the next fix the first of the session', () {
    policy.evaluate(_fix());
    policy.evaluate(_fix(atSeconds: 5));

    policy.reset();

    expect(policy.lastEnqueued, isNull);
    expect(policy.isMoving, isTrue);
    expect(policy.evaluate(_fix(atSeconds: 6)), SamplingDecision.enqueue);
  });

  group('distanceMeters', () {
    test('is zero for the same point', () {
      expect(distanceMeters(_lat, _lng, _lat, _lng), 0);
    });

    test('measures about 111 m per thousandth of a degree of latitude', () {
      expect(
        distanceMeters(_lat, _lng, _lat + 0.001, _lng),
        closeTo(111.2, 0.5),
      );
    });

    test('measures a longitude step shorter away from the equator', () {
      final east = distanceMeters(_lat, _lng, _lat, _lng + 0.001);

      expect(east, closeTo(106.1, 0.5));
    });
  });
}
