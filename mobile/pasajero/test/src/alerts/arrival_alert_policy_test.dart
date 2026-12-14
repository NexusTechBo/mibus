import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/alerts/arrival_alert.dart';

void main() {
  const policy = ArrivalAlertPolicy();
  final now = DateTime.utc(2026, 12, 10, 14);

  ArrivalAlert create({Iterable<ArrivalCandidate> current = const []}) =>
      policy.create(
        lineId: 'line-105',
        direction: Direction.outbound,
        lineCode: '105',
        destination: 'La Cancha',
        now: now,
        current: current,
      );

  group('create', () {
    test('expires 45 minutes after it is created', () {
      final alert = create();

      expect(alert.createdAt, now);
      expect(alert.expiresAt, now.add(const Duration(minutes: 45)));
      expect(alert.title, 'Línea 105 · hacia La Cancha');
    });

    test('ignores the buses that are already within the threshold', () {
      final alert = create(
        current: [
          (busId: 'near', etaSeconds: 120),
          (busId: 'edge', etaSeconds: 180),
          (busId: 'far', etaSeconds: 181),
        ],
      );

      expect(alert.ignoredBusIds, {'near', 'edge'});
    });
  });

  group('threshold', () {
    test('fires when the closest bus is at 180 s or less', () {
      final alert = create();

      expect(policy.shouldFire(policy.closest(alert, [])), isFalse);
      expect(
        policy.shouldFire(
          policy.closest(alert, [
            (busId: 'a', etaSeconds: 400),
            (busId: 'b', etaSeconds: 181),
          ]),
        ),
        isFalse,
      );
      expect(
        policy.shouldFire(
          policy.closest(alert, [
            (busId: 'a', etaSeconds: 400),
            (busId: 'b', etaSeconds: 180),
          ]),
        ),
        isTrue,
      );
    });

    test('does not fire for an ignored bus but does for the next one', () {
      final alert = create(current: [(busId: 'near', etaSeconds: 90)]);

      final closest = policy.closest(alert, [
        (busId: 'near', etaSeconds: 30),
        (busId: 'next', etaSeconds: 500),
      ]);
      expect(closest?.busId, 'next');
      expect(policy.shouldFire(closest), isFalse);

      expect(
        policy.shouldFire(
          policy.closest(alert, [
            (busId: 'near', etaSeconds: 10),
            (busId: 'next', etaSeconds: 170),
          ]),
        ),
        isTrue,
      );
    });

    test('describes the live arrival in minutes', () {
      final alert = create();

      expect(policy.liveBody(alert, 150), 'La 105 llega en ~3 min');
      expect(policy.liveBody(alert, 20), 'La 105 está llegando');
    });
  });

  group('expiry', () {
    test('is expired from the expiry instant on', () {
      final alert = create();

      expect(
        policy.isExpired(alert, now.add(const Duration(minutes: 44))),
        isFalse,
      );
      expect(
        policy.isExpired(alert, now.add(const Duration(minutes: 45))),
        isTrue,
      );
    });
  });

  group('schedule', () {
    test('schedules the notification for ETA minus 3 minutes', () {
      final alert = create();
      final estimate = AlertEstimate(etaSeconds: 600, at: now);

      final plan = policy.schedule(
        alert,
        estimate,
        now.add(const Duration(seconds: 10)),
      );

      expect(plan?.at, now.add(const Duration(minutes: 7)));
      expect(plan?.body, 'La 105 llegaría en ~3 min');
    });

    test('never schedules in the past', () {
      final alert = create();
      final estimate = AlertEstimate(etaSeconds: 200, at: now);
      final later = now.add(const Duration(minutes: 1));

      final plan = policy.schedule(alert, estimate, later);

      expect(plan?.at, later.add(policy.minimumLead));
    });

    test('does not schedule without an estimate or after the expiry', () {
      final alert = create();

      expect(policy.schedule(alert, null, now), isNull);
      expect(
        policy.schedule(
          alert,
          AlertEstimate(etaSeconds: 50 * 60, at: now),
          now,
        ),
        isNull,
      );
      expect(
        policy.schedule(
          alert,
          AlertEstimate(etaSeconds: 600, at: now),
          now.add(const Duration(minutes: 45)),
        ),
        isNull,
      );
    });
  });

  group('cancellation on return', () {
    test('a scheduled alert counts as delivered once its time passed', () {
      final scheduled = create().withScheduledAt(
        now.add(const Duration(minutes: 5)),
      );

      expect(
        policy.deliveredWhileAway(
          scheduled,
          now.add(const Duration(minutes: 4)),
        ),
        isFalse,
      );
      expect(
        policy.deliveredWhileAway(
          scheduled,
          now.add(const Duration(minutes: 5)),
        ),
        isTrue,
      );
      expect(policy.deliveredWhileAway(create(), now), isFalse);
    });
  });

  test('round-trips through JSON', () {
    final alert = create(current: [(busId: 'near', etaSeconds: 60)])
        .withScheduledAt(now.add(const Duration(minutes: 2)));

    final restored = ArrivalAlert.tryFromJson(alert.toJson())!;

    expect(restored.key, alert.key);
    expect(restored.lineCode, '105');
    expect(restored.destination, 'La Cancha');
    expect(restored.expiresAt, alert.expiresAt);
    expect(restored.ignoredBusIds, {'near'});
    expect(restored.scheduledAt, alert.scheduledAt);
    expect(ArrivalAlert.tryFromJson({'lineId': 1}), isNull);
  });
}
