import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/lines/staleness_policy.dart';

void main() {
  const policy = StalenessPolicy();

  BusFreshness classify(int seconds, [double? speedKmh]) => policy.classify(
    sinceUpdate: Duration(seconds: seconds),
    speedKmh: speedKmh,
  );

  group('StalenessPolicy', () {
    test('a moving bus turns stale after 25 s', () {
      expect(classify(25, 5), BusFreshness.fresh);
      expect(classify(26, 5), BusFreshness.stale);
      expect(classify(26, 40), BusFreshness.stale);
    });

    test('a stopped bus or one without speed turns stale after 45 s', () {
      expect(classify(40, 4.9), BusFreshness.fresh);
      expect(classify(45), BusFreshness.fresh);
      expect(classify(46), BusFreshness.stale);
      expect(classify(46, 0), BusFreshness.stale);
    });

    test('hides any bus not updated for more than 2 minutes', () {
      expect(classify(120, 30), BusFreshness.stale);
      expect(classify(121, 30), BusFreshness.hidden);
      expect(classify(121), BusFreshness.hidden);
    });
  });
}
