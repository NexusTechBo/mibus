import 'dart:math';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/session_id.dart';

import 'fakes.dart';

final _uuidV4 = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$',
);

void main() {
  group('generateSessionId', () {
    test('returns a lowercase UUID version 4', () {
      for (var seed = 0; seed < 200; seed++) {
        expect(generateSessionId(Random(seed)), matches(_uuidV4));
      }
    });

    test('returns a valid UUID with the secure default generator', () {
      expect(generateSessionId(), matches(_uuidV4));
    });

    test('forces the version and variant bits', () {
      expect(
        generateSessionId(ConstantRandom(intValue: 0)),
        '00000000-0000-4000-8000-000000000000',
      );
      expect(
        generateSessionId(ConstantRandom(intValue: 255)),
        'ffffffff-ffff-4fff-bfff-ffffffffffff',
      );
    });

    test('is reproducible with the same seed', () {
      expect(generateSessionId(Random(7)), generateSessionId(Random(7)));
    });

    test('gives a different id each time the service starts', () {
      final ids = {for (var i = 0; i < 500; i++) generateSessionId()};

      expect(ids, hasLength(500));
    });
  });
}
