import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';

// JSON examples copied from docs/02-arquitectura.md, section
// "Prueba de concepto del Hito 1".
const _positionJson = '''
{ "seq": 1842, "lat": -17.3935, "lng": -66.1570, "accuracyM": 8.5,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z" }
''';

const _resultJson = '''
{ "accepted": 11, "duplicates": 1, "rejected": 0, "lastSeq": 1842 }
''';

const _busMovedJson = '''
{ "busId": "00000000-0000-0000-0000-00000000b001",
  "lineId": "00000000-0000-0000-0000-000000000105",
  "direction": "Outbound", "lat": -17.3935, "lng": -66.1570,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z" }
''';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _recordedAt = DateTime.utc(2026, 12, 3, 14, 5, 10, 123);

Map<String, Object?> _decode(String json) =>
    (jsonDecode(json) as Map).cast<String, Object?>();

/// Encodes and decodes [value], as it would travel on the wire.
Map<String, Object?> _wire(Map<String, Object?> value) =>
    _decode(jsonEncode(value));

void main() {
  group('Direction', () {
    test('parses the wire names of the contract', () {
      expect(Direction.fromJson('Outbound'), Direction.outbound);
      expect(Direction.fromJson('Inbound'), Direction.inbound);
    });

    test('writes the wire names of the contract', () {
      expect(Direction.outbound.toJson(), 'Outbound');
      expect(Direction.inbound.toJson(), 'Inbound');
    });

    test('labels the directions in Spanish', () {
      expect(Direction.outbound.label, 'Ida');
      expect(Direction.inbound.label, 'Vuelta');
    });

    test('rejects unknown, lowercase, numeric and null values', () {
      for (final value in <Object?>[
        'Sideways',
        'outbound',
        'INBOUND',
        0,
        null,
      ]) {
        expect(
          () => Direction.fromJson(value),
          throwsFormatException,
          reason: 'value: $value',
        );
      }
    });
  });

  group('Position', () {
    test('parses the example of the contract', () {
      final position = Position.fromJson(_decode(_positionJson));

      expect(position.seq, 1842);
      expect(position.lat, -17.3935);
      expect(position.lng, -66.1570);
      expect(position.accuracyM, 8.5);
      expect(position.speedKmh, 23.4);
      expect(position.heading, 270);
      expect(position.recordedAt, _recordedAt);
      expect(position.recordedAt.isUtc, isTrue);
    });

    test('round-trips the example of the contract', () {
      final json = _decode(_positionJson);

      expect(_wire(Position.fromJson(json).toJson()), json);
    });

    test('writes camelCase keys and the date as ISO-8601 UTC', () {
      final json = Position(
        seq: 1,
        lat: -17.3935,
        lng: -66.157,
        accuracyM: 8.5,
        speedKmh: 23.4,
        heading: 270,
        recordedAt: _recordedAt,
      ).toJson();

      expect(json.keys, [
        'seq',
        'lat',
        'lng',
        'accuracyM',
        'speedKmh',
        'heading',
        'recordedAt',
      ]);
      expect(json['recordedAt'], '2026-12-03T14:05:10.123Z');
    });

    test('writes a local date converted to UTC', () {
      final json = Position(
        seq: 1,
        lat: 0,
        lng: 0,
        accuracyM: 1,
        recordedAt: _recordedAt.toLocal(),
      ).toJson();

      expect(json['recordedAt'], '2026-12-03T14:05:10.123Z');
    });

    test('converts a date with an offset to UTC', () {
      final json = _decode(_positionJson)
        ..['recordedAt'] = '2026-12-03T10:05:10.123-04:00';

      final position = Position.fromJson(json);

      expect(position.recordedAt.isUtc, isTrue);
      expect(position.recordedAt, _recordedAt);
    });

    test('reads null speedKmh and heading as null', () {
      final json = _decode(_positionJson)
        ..['speedKmh'] = null
        ..['heading'] = null;

      final position = Position.fromJson(json);

      expect(position.speedKmh, isNull);
      expect(position.heading, isNull);
    });

    test('reads omitted speedKmh and heading as null', () {
      final json = _decode(_positionJson)
        ..remove('speedKmh')
        ..remove('heading');

      final position = Position.fromJson(json);

      expect(position.speedKmh, isNull);
      expect(position.heading, isNull);
    });

    test('writes unknown speedKmh and heading as explicit nulls', () {
      final json = _wire(
        Position(
          seq: 7,
          lat: -17.39,
          lng: -66.15,
          accuracyM: 12,
          recordedAt: _recordedAt,
        ).toJson(),
      );

      expect(json.containsKey('speedKmh'), isTrue);
      expect(json['speedKmh'], isNull);
      expect(json.containsKey('heading'), isTrue);
      expect(json['heading'], isNull);
      expect(Position.fromJson(json).speedKmh, isNull);
    });

    test('accepts an integral double as seq', () {
      final json = _decode(_positionJson)..['seq'] = 1842.0;

      expect(Position.fromJson(json).seq, 1842);
    });

    test('accepts integer coordinates and accuracy', () {
      final json = _decode(_positionJson)
        ..['lat'] = -17
        ..['accuracyM'] = 8;

      final position = Position.fromJson(json);

      expect(position.lat, -17.0);
      expect(position.accuracyM, 8.0);
    });

    group('throws a FormatException', () {
      final cases = <String, void Function(Map<String, Object?>)>{
        'without seq': (json) => json.remove('seq'),
        'with a fractional seq': (json) => json['seq'] = 1842.5,
        'with seq as text': (json) => json['seq'] = '1842',
        'without lat': (json) => json.remove('lat'),
        'with lat as text': (json) => json['lat'] = '-17.39',
        'without accuracyM': (json) => json.remove('accuracyM'),
        'with speedKmh as text': (json) => json['speedKmh'] = 'rápido',
        'with heading as text': (json) => json['heading'] = 'N',
        'without recordedAt': (json) => json.remove('recordedAt'),
        'with an invalid recordedAt': (json) => json['recordedAt'] = 'ayer',
        'with recordedAt as a number': (json) => json['recordedAt'] = 0,
      };
      cases.forEach((name, mutate) {
        test(name, () {
          final json = _decode(_positionJson);
          mutate(json);

          expect(() => Position.fromJson(json), throwsFormatException);
        });
      });
    });

    test('is equal to a position with the same fields', () {
      final a = Position.fromJson(_decode(_positionJson));
      final b = Position.fromJson(_decode(_positionJson));

      expect(a, b);
      expect(a.hashCode, b.hashCode);
      expect(a, isNot(Position.fromJson(_decode(_positionJson)..['seq'] = 1)));
    });
  });

  group('PositionBatch', () {
    Map<String, Object?> batchJson() => {
      'sessionId': _sessionId,
      'positions': [
        _decode(_positionJson)..['seq'] = 1841,
        _decode(_positionJson),
      ],
    };

    test('parses the session and the positions in order', () {
      final batch = PositionBatch.fromJson(batchJson());

      expect(batch.sessionId, _sessionId);
      expect(batch.positions.map((p) => p.seq), [1841, 1842]);
      expect(batch.positions.last.recordedAt, _recordedAt);
    });

    test('round-trips through JSON text', () {
      final json = batchJson();

      expect(_wire(PositionBatch.fromJson(json).toJson()), _wire(json));
    });

    test('writes positions with null optional fields', () {
      final batch = PositionBatch(
        sessionId: _sessionId,
        positions: [
          Position(
            seq: 1,
            lat: -17.39,
            lng: -66.15,
            accuracyM: 5,
            recordedAt: _recordedAt,
          ),
        ],
      );

      final json = _wire(batch.toJson());
      final position = (json['positions']! as List).single as Map;

      expect(json['sessionId'], _sessionId);
      expect(position['speedKmh'], isNull);
      expect(position['heading'], isNull);
      expect(position['recordedAt'], '2026-12-03T14:05:10.123Z');
    });

    test('keeps an unmodifiable copy of the positions', () {
      final positions = [Position.fromJson(_decode(_positionJson))];
      final batch = PositionBatch(sessionId: _sessionId, positions: positions);

      positions.clear();

      expect(batch.positions, hasLength(1));
      expect(
        () => batch.positions.add(batch.positions.first),
        throwsUnsupportedError,
      );
    });

    test('throws a FormatException if positions is not a list', () {
      final json = batchJson()..['positions'] = {'seq': 1};

      expect(() => PositionBatch.fromJson(json), throwsFormatException);
    });

    test('throws a FormatException if a position is not an object', () {
      final json = batchJson()..['positions'] = [1842];

      expect(() => PositionBatch.fromJson(json), throwsFormatException);
    });

    test('throws a FormatException without sessionId', () {
      final json = batchJson()..remove('sessionId');

      expect(() => PositionBatch.fromJson(json), throwsFormatException);
    });
  });

  group('PositionBatchResult', () {
    test('parses the example of the contract', () {
      final result = PositionBatchResult.fromJson(_decode(_resultJson));

      expect(
        result,
        const PositionBatchResult(
          accepted: 11,
          duplicates: 1,
          rejected: 0,
          lastSeq: 1842,
        ),
      );
    });

    test('round-trips the example of the contract', () {
      final json = _decode(_resultJson);

      expect(_wire(PositionBatchResult.fromJson(json).toJson()), json);
    });

    test('throws a FormatException if a counter is missing', () {
      for (final key in ['accepted', 'duplicates', 'rejected', 'lastSeq']) {
        final json = _decode(_resultJson)..remove(key);

        expect(
          () => PositionBatchResult.fromJson(json),
          throwsFormatException,
          reason: 'without $key',
        );
      }
    });

    test('throws a FormatException if lastSeq is not an integer', () {
      final json = _decode(_resultJson)..['lastSeq'] = '1842';

      expect(() => PositionBatchResult.fromJson(json), throwsFormatException);
    });
  });

  group('BusMoved', () {
    test('parses the example of the contract', () {
      final event = BusMoved.fromJson(_decode(_busMovedJson));

      expect(event.busId, pocBus1Id);
      expect(event.lineId, pocLine105Id);
      expect(event.direction, Direction.outbound);
      expect(event.lat, -17.3935);
      expect(event.lng, -66.1570);
      expect(event.speedKmh, 23.4);
      expect(event.heading, 270);
      expect(event.recordedAt, _recordedAt);
      expect(event.recordedAt.isUtc, isTrue);
    });

    test('round-trips the example of the contract', () {
      final json = _decode(_busMovedJson);

      expect(_wire(BusMoved.fromJson(json).toJson()), json);
    });

    test('parses the Inbound direction', () {
      final json = _decode(_busMovedJson)..['direction'] = 'Inbound';

      expect(BusMoved.fromJson(json).direction, Direction.inbound);
    });

    test('reads null and omitted speedKmh and heading as null', () {
      final withNulls = _decode(_busMovedJson)
        ..['speedKmh'] = null
        ..['heading'] = null;
      final omitted = _decode(_busMovedJson)
        ..remove('speedKmh')
        ..remove('heading');

      for (final json in [withNulls, omitted]) {
        final event = BusMoved.fromJson(json);
        expect(event.speedKmh, isNull);
        expect(event.heading, isNull);
      }
    });

    test('writes unknown speedKmh and heading as explicit nulls', () {
      final event = BusMoved(
        busId: pocBus2Id,
        lineId: pocLine105Id,
        direction: Direction.inbound,
        lat: -17.39,
        lng: -66.15,
        recordedAt: _recordedAt,
      );

      final json = _wire(event.toJson());

      expect(json['direction'], 'Inbound');
      expect(json.containsKey('speedKmh'), isTrue);
      expect(json['speedKmh'], isNull);
      expect(json.containsKey('heading'), isTrue);
      expect(json['heading'], isNull);
      expect(json['recordedAt'], '2026-12-03T14:05:10.123Z');
      expect(BusMoved.fromJson(json), event);
    });

    test('throws a FormatException for an unknown direction', () {
      final json = _decode(_busMovedJson)..['direction'] = 'outbound';

      expect(() => BusMoved.fromJson(json), throwsFormatException);
    });

    test('throws a FormatException without busId', () {
      final json = _decode(_busMovedJson)..remove('busId');

      expect(() => BusMoved.fromJson(json), throwsFormatException);
    });

    test('is equal to an event with the same fields', () {
      final a = BusMoved.fromJson(_decode(_busMovedJson));
      final b = BusMoved.fromJson(_decode(_busMovedJson));

      expect(a, b);
      expect(a.hashCode, b.hashCode);
      expect(
        a,
        isNot(BusMoved.fromJson(_decode(_busMovedJson)..['heading'] = 90)),
      );
    });
  });
}
