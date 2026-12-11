import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/api.dart' show BusNeighbor, BusNeighbors;
import 'package:mibus_core/api.dart' as api show BusProgress;
import 'package:mibus_core/mibus_core.dart';

import 'fixtures.dart';

const _positionJson = '''
{ "seq": 1842, "lat": -17.3935, "lng": -66.1570, "accuracyM": 8.5,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z" }
''';

const _resultJson = '''
{ "accepted": 11, "duplicates": 1, "rejected": 0, "lastSeq": 1842,
  "shiftClosed": false }
''';

const _resultWithNeighborsJson = '''
{ "accepted": 11, "duplicates": 1, "rejected": 0, "lastSeq": 1842,
  "neighbors": {
    "ahead": { "busId": "00000000-0000-0000-0000-00000000b027",
               "internalNumber": "27", "gapM": 640, "gapMinutes": 3 },
    "behind": { "busId": "00000000-0000-0000-0000-00000000b008",
                "internalNumber": "8", "gapM": 1210, "gapMinutes": 5 },
    "computedAt": "2026-12-03T14:05:11.000Z" },
  "shiftClosed": false }
''';

const _resultWithProgressJson = '''
{ "accepted": 11, "duplicates": 1, "rejected": 0, "lastSeq": 1842,
  "progress": { "tripId": "00000000-0000-0000-0000-0000000t0001",
                "progressM": 2811, "routeLengthM": 4535,
                "recordedAt": "2026-12-04T14:05:10.123Z" },
  "shiftClosed": false }
''';

const _busMovedJson = '''
{ "busId": "00000000-0000-0000-0000-00000000b001",
  "lineId": "00000000-0000-0000-0000-000000000105",
  "direction": "Outbound", "lat": -17.3935, "lng": -66.1570,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z" }
''';

const _busMovedFullJson = '''
{ "busId": "00000000-0000-0000-0000-00000000b001",
  "lineId": "00000000-0000-0000-0000-000000000105",
  "direction": "Outbound", "lat": -17.3935, "lng": -66.1570,
  "speedKmh": 23.4, "heading": 270, "recordedAt": "2026-12-03T14:05:10.123Z",
  "internalNumber": "12", "plate": "9001XYZ",
  "progressM": 1830, "routeLengthM": 4535,
  "avgSpeedKmh": 18.2,
  "occupancy": "Seats",
  "routeId": "00000000-0000-0000-0000-0000000a0105" }
''';

const _busRemovedJson = '''
{ "busId": "00000000-0000-0000-0000-00000000b001",
  "lineId": "00000000-0000-0000-0000-000000000105",
  "direction": "Inbound", "reason": "DirectionChanged" }
''';

const _newBusMovedFields = [
  'internalNumber',
  'plate',
  'progressM',
  'routeLengthM',
  'avgSpeedKmh',
  'occupancy',
  'routeId',
];

const _routeId = '00000000-0000-0000-0000-0000000a0105';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _recordedAt = DateTime.utc(2026, 12, 3, 14, 5, 10, 123);

Map<String, Object?> _decode(String json) =>
    (jsonDecode(json) as Map).cast<String, Object?>();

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

    test('reads shiftClosed and takes false when an old server omits it', () {
      final closed = PositionBatchResult.fromJson(
        _decode(_resultJson)..['shiftClosed'] = true,
      );
      final old = PositionBatchResult.fromJson(
        _decode(_resultJson)..remove('shiftClosed'),
      );
      final explicitNull = PositionBatchResult.fromJson(
        _decode(_resultJson)..['shiftClosed'] = null,
      );

      expect(closed.shiftClosed, isTrue);
      expect(closed.toJson()['shiftClosed'], isTrue);
      expect(old.shiftClosed, isFalse);
      expect(old.lastSeq, 1842);
      expect(explicitNull.shiftClosed, isFalse);
      expect(old.toJson()['shiftClosed'], isFalse);
    });

    test('shiftClosed takes part in equality, hashCode and toString', () {
      const open = PositionBatchResult(
        accepted: 1,
        duplicates: 0,
        rejected: 0,
        lastSeq: 7,
      );
      const closed = PositionBatchResult(
        accepted: 1,
        duplicates: 0,
        rejected: 0,
        lastSeq: 7,
        shiftClosed: true,
      );

      expect(open, isNot(closed));
      expect(open.hashCode, isNot(closed.hashCode));
      expect(closed.toString(), contains('shiftClosed: true'));
      expect(
        closed,
        const PositionBatchResult(
          accepted: 1,
          duplicates: 0,
          rejected: 0,
          lastSeq: 7,
          shiftClosed: true,
        ),
      );
    });

    test('throws a FormatException if lastSeq is not an integer', () {
      final json = _decode(_resultJson)..['lastSeq'] = '1842';

      expect(() => PositionBatchResult.fromJson(json), throwsFormatException);
    });

    test('has no progress when the field is missing or null', () {
      final missing = PositionBatchResult.fromJson(_decode(_resultJson));
      final explicitNull = PositionBatchResult.fromJson(
        _decode(_resultJson)..['progress'] = null,
      );

      expect(missing.progress, isNull);
      expect(explicitNull.progress, isNull);
      expect(explicitNull.toJson().containsKey('progress'), isFalse);
    });

    test('parses the own progress of the bus', () {
      final result = PositionBatchResult.fromJson(
        _decode(_resultWithProgressJson),
      );

      final progress = result.progress!;
      expect(progress, isA<api.BusProgress>());
      expect(progress.tripId, '00000000-0000-0000-0000-0000000t0001');
      expect(progress.progressM, 2811);
      expect(progress.routeLengthM, 4535);
      expect(progress.recordedAt, DateTime.utc(2026, 12, 4, 14, 5, 10, 123));
      expect(progress.recordedAt.isUtc, isTrue);
    });

    test('round-trips the example with progress and compares it', () {
      final json = _decode(_resultWithProgressJson);
      final a = PositionBatchResult.fromJson(json);

      expect(_wire(a.toJson()), json);
      expect(a, PositionBatchResult.fromJson(_decode(_resultWithProgressJson)));
      expect(a, isNot(PositionBatchResult.fromJson(_decode(_resultJson))));
    });

    test('keeps the confirmation when progress is malformed', () {
      final json = _decode(_resultWithProgressJson);
      (json['progress']! as Map<String, Object?>)['progressM'] = 'mucho';

      final result = PositionBatchResult.fromJson(json);

      expect(result.progress, isNull);
      expect(result.lastSeq, 1842);
    });

    test('has no neighbors when the field is missing or null', () {
      final missing = PositionBatchResult.fromJson(_decode(_resultJson));
      final explicitNull = PositionBatchResult.fromJson(
        _decode(_resultJson)..['neighbors'] = null,
      );

      expect(missing.neighbors, isNull);
      expect(explicitNull.neighbors, isNull);
      expect(explicitNull.toJson().containsKey('neighbors'), isFalse);
    });

    test('parses the neighbors ahead and behind', () {
      final result = PositionBatchResult.fromJson(
        _decode(_resultWithNeighborsJson),
      );

      final BusNeighbors(:ahead, :behind, :computedAt) = result.neighbors!;
      expect(ahead, isA<BusNeighbor>());
      expect(ahead!.busId, '00000000-0000-0000-0000-00000000b027');
      expect(ahead.internalNumber, '27');
      expect(ahead.gapM, 640);
      expect(ahead.gapMinutes, 3);
      expect(behind!.busId, '00000000-0000-0000-0000-00000000b008');
      expect(behind.internalNumber, '8');
      expect(behind.gapM, 1210);
      expect(behind.gapMinutes, 5);
      expect(computedAt, DateTime.utc(2026, 12, 3, 14, 5, 11));
      expect(computedAt.isUtc, isTrue);
      expect(result.lastSeq, 1842);
    });

    test('two results with the same neighbors are equal', () {
      final a = PositionBatchResult.fromJson(_decode(_resultWithNeighborsJson));
      final b = PositionBatchResult.fromJson(_decode(_resultWithNeighborsJson));

      expect(a, b);
      expect(a.hashCode, b.hashCode);
      expect(a, isNot(PositionBatchResult.fromJson(_decode(_resultJson))));
    });

    test('round-trips the example with neighbors', () {
      final json = _decode(_resultWithNeighborsJson);

      expect(_wire(PositionBatchResult.fromJson(json).toJson()), json);
    });

    test('accepts ahead and behind in null', () {
      final json = _decode(_resultWithNeighborsJson);
      final neighbors = json['neighbors']! as Map<String, Object?>;
      neighbors['ahead'] = null;
      neighbors['behind'] = null;

      final result = PositionBatchResult.fromJson(json);

      expect(result.neighbors, isNotNull);
      expect(result.neighbors!.ahead, isNull);
      expect(result.neighbors!.behind, isNull);
      expect(
        result.neighbors!.computedAt,
        DateTime.utc(2026, 12, 3, 14, 5, 11),
      );
    });

    test('keeps the confirmation when neighbors are malformed', () {
      final malformed = <String, void Function(Map<String, Object?>)>{
        'ahead with wrong types': (n) =>
            n['ahead'] = {'busId': 27, 'gapM': 'far'},
        'behind is text': (n) => n['behind'] = 'unknown',
        'ahead without internalNumber': (n) =>
            (n['ahead']! as Map<String, Object?>).remove('internalNumber'),
        'invalid computedAt': (n) => n['computedAt'] = 'yesterday',
        'missing computedAt': (n) => n.remove('computedAt'),
      };

      for (final MapEntry(key: reason, value: corrupt) in malformed.entries) {
        final json = _decode(_resultWithNeighborsJson);
        corrupt(json['neighbors']! as Map<String, Object?>);

        final result = PositionBatchResult.fromJson(json);

        expect(result.neighbors, isNull, reason: reason);
        expect(result.accepted, 11, reason: reason);
        expect(result.lastSeq, 1842, reason: reason);
      }
    });

    test('ignores unknown keys inside neighbors', () {
      final json = _decode(_resultWithNeighborsJson);
      (json['neighbors']! as Map<String, Object?>)['extra'] = true;

      final result = PositionBatchResult.fromJson(json);

      expect(result.neighbors!.ahead!.internalNumber, '27');
    });

    test('reads neighbors from maps without string keys', () {
      final json = _decode(_resultJson)
        ..['neighbors'] = <Object?, Object?>{
          'ahead': <Object?, Object?>{
            'busId': '00000000-0000-0000-0000-00000000b027',
            'internalNumber': '27',
            'gapM': 640,
            'gapMinutes': 3,
          },
          'behind': null,
          'computedAt': '2026-12-03T14:05:11.000Z',
        };

      final result = PositionBatchResult.fromJson(json);

      expect(result.neighbors!.ahead!.gapM, 640);
      expect(result.neighbors!.behind, isNull);
    });

    test('ignores neighbors that are not an object', () {
      final json = _decode(_resultJson)..['neighbors'] = [1, 2];

      final result = PositionBatchResult.fromJson(json);

      expect(result.neighbors, isNull);
      expect(result.lastSeq, 1842);
    });
  });

  group('BusMoved', () {
    test('parses the example of the contract', () {
      final event = BusMoved.fromJson(_decode(_busMovedJson));

      expect(event.busId, testBus1Id);
      expect(event.lineId, testLine105Id);
      expect(event.direction, Direction.outbound);
      expect(event.lat, -17.3935);
      expect(event.lng, -66.1570);
      expect(event.speedKmh, 23.4);
      expect(event.heading, 270);
      expect(event.recordedAt, _recordedAt);
      expect(event.recordedAt.isUtc, isTrue);
    });

    test('round-trips the example of the contract', () {
      final json = _decode(_busMovedFullJson);

      expect(_wire(BusMoved.fromJson(json).toJson()), json);
    });

    test('parses the new public fields of the contract', () {
      final event = BusMoved.fromJson(_decode(_busMovedFullJson));

      expect(event.busId, testBus1Id);
      expect(event.recordedAt, _recordedAt);
      expect(event.internalNumber, '12');
      expect(event.plate, '9001XYZ');
      expect(event.progressM, 1830);
      expect(event.routeLengthM, 4535);
      expect(event.avgSpeedKmh, 18.2);
      expect(event.occupancy, Occupancy.seats);
      expect(event.routeId, _routeId);
    });

    test('parses a payload without routeId as a null route', () {
      final json = _decode(_busMovedFullJson)..remove('routeId');

      final event = BusMoved.fromJson(json);

      expect(event.routeId, isNull);
      expect(event.occupancy, Occupancy.seats);
    });

    test('parses an explicit null routeId as a null route', () {
      final json = _decode(_busMovedFullJson)..['routeId'] = null;

      expect(BusMoved.fromJson(json).routeId, isNull);
    });

    test('rejects a routeId that is not text', () {
      final json = _decode(_busMovedFullJson)..['routeId'] = 105;

      expect(() => BusMoved.fromJson(json), throwsFormatException);
    });

    test('takes routeId into account for equality', () {
      final withRoute = BusMoved.fromJson(_decode(_busMovedFullJson));
      final withoutRoute = BusMoved.fromJson(
        _decode(_busMovedFullJson)..remove('routeId'),
      );

      expect(withRoute, isNot(withoutRoute));
    });

    test('parses an old payload without the new fields', () {
      final event = BusMoved.fromJson(_decode(_busMovedJson));

      expect(event.internalNumber, isNull);
      expect(event.plate, isNull);
      expect(event.progressM, isNull);
      expect(event.routeLengthM, isNull);
      expect(event.avgSpeedKmh, isNull);
      expect(event.occupancy, isNull);
      expect(event.routeId, isNull);
    });

    test('round-trips an old payload adding the new fields as nulls', () {
      final json = _wire(BusMoved.fromJson(_decode(_busMovedJson)).toJson());

      for (final key in _newBusMovedFields) {
        expect(json.containsKey(key), isTrue, reason: key);
        expect(json[key], isNull, reason: key);
      }
      expect(
        Map.fromEntries(
          json.entries.where((e) => !_newBusMovedFields.contains(e.key)),
        ),
        _decode(_busMovedJson),
      );
    });

    test('reads explicit nulls in the new fields as null', () {
      final json = _decode(_busMovedFullJson);
      for (final key in _newBusMovedFields) {
        json[key] = null;
      }

      expect(
        BusMoved.fromJson(json),
        BusMoved.fromJson(_decode(_busMovedJson)),
      );
    });

    test('accepts integral doubles as progressM and routeLengthM', () {
      final json = _decode(_busMovedFullJson)
        ..['progressM'] = 1830.0
        ..['routeLengthM'] = 4535.0;

      final event = BusMoved.fromJson(json);

      expect(event.progressM, 1830);
      expect(event.routeLengthM, 4535);
    });

    test('parses every occupancy level', () {
      for (final (wire, occupancy) in [
        ('Empty', Occupancy.empty),
        ('Seats', Occupancy.seats),
        ('Full', Occupancy.full),
      ]) {
        final json = _decode(_busMovedFullJson)..['occupancy'] = wire;

        expect(BusMoved.fromJson(json).occupancy, occupancy);
      }
    });

    test('reads an unknown occupancy as null keeping the event', () {
      for (final value in <Object?>['Medium', 'seats', 2]) {
        final json = _decode(_busMovedFullJson)..['occupancy'] = value;

        final event = BusMoved.fromJson(json);

        expect(event.occupancy, isNull, reason: 'value: $value');
        expect(event.internalNumber, '12');
        expect(event.progressM, 1830);
      }
    });

    group('throws a FormatException in a new field', () {
      final cases = <String, void Function(Map<String, Object?>)>{
        'with internalNumber as a number': (json) =>
            json['internalNumber'] = 12,
        'with plate as a number': (json) => json['plate'] = 9001,
        'with a fractional progressM': (json) => json['progressM'] = 1830.5,
        'with routeLengthM as text': (json) => json['routeLengthM'] = '4535',
        'with avgSpeedKmh as text': (json) => json['avgSpeedKmh'] = 'lento',
      };
      cases.forEach((name, mutate) {
        test(name, () {
          final json = _decode(_busMovedFullJson);
          mutate(json);

          expect(() => BusMoved.fromJson(json), throwsFormatException);
        });
      });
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
        busId: testBus2Id,
        lineId: testLine105Id,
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

    test('takes the new fields into account for equality', () {
      final full = BusMoved.fromJson(_decode(_busMovedFullJson));

      expect(full, BusMoved.fromJson(_decode(_busMovedFullJson)));
      expect(
        full.hashCode,
        BusMoved.fromJson(_decode(_busMovedFullJson)).hashCode,
      );
      expect(
        full,
        isNot(
          BusMoved.fromJson(_decode(_busMovedFullJson)..['occupancy'] = 'Full'),
        ),
      );
      expect(full, isNot(BusMoved.fromJson(_decode(_busMovedJson))));
    });
  });

  group('Occupancy', () {
    test('parses and writes the wire names of the contract', () {
      for (final (wire, occupancy) in [
        ('Empty', Occupancy.empty),
        ('Seats', Occupancy.seats),
        ('Full', Occupancy.full),
      ]) {
        expect(Occupancy.fromJson(wire), occupancy);
        expect(occupancy.toJson(), wire);
      }
    });

    test('labels the levels in Spanish', () {
      expect(Occupancy.values.map((o) => o.label), [
        'Vacío',
        'Con asientos',
        'Lleno',
      ]);
    });

    test('rejects unknown, lowercase, numeric and null values', () {
      for (final value in <Object?>['Medium', 'full', 2, null]) {
        expect(
          () => Occupancy.fromJson(value),
          throwsFormatException,
          reason: 'value: $value',
        );
      }
    });

    test('tryFromJson reads unknown, lowercase, numeric and null as null', () {
      for (final value in <Object?>['Medium', 'full', 2, null]) {
        expect(Occupancy.tryFromJson(value), isNull, reason: 'value: $value');
      }
      expect(Occupancy.tryFromJson('Full'), Occupancy.full);
    });
  });

  group('BusRemoved', () {
    test('parses the example of the contract', () {
      final event = BusRemoved.fromJson(_decode(_busRemovedJson));

      expect(
        event,
        const BusRemoved(
          busId: testBus1Id,
          lineId: testLine105Id,
          direction: Direction.inbound,
          reason: BusRemovedReason.directionChanged,
        ),
      );
    });

    test('round-trips the example of the contract', () {
      final json = _decode(_busRemovedJson);

      expect(_wire(BusRemoved.fromJson(json).toJson()), json);
    });

    test('parses the ShiftEnded reason', () {
      final json = _decode(_busRemovedJson)..['reason'] = 'ShiftEnded';

      expect(BusRemoved.fromJson(json).reason, BusRemovedReason.shiftEnded);
    });

    test('reads a missing or unknown reason as null keeping the event', () {
      final cases = <String, void Function(Map<String, Object?>)>{
        'without reason': (json) => json.remove('reason'),
        'with a null reason': (json) => json['reason'] = null,
        'with an unknown reason': (json) => json['reason'] = 'Breakdown',
        'with a lowercase reason': (json) => json['reason'] = 'shiftEnded',
        'with a numeric reason': (json) => json['reason'] = 1,
      };
      cases.forEach((name, mutate) {
        final json = _decode(_busRemovedJson);
        mutate(json);

        expect(
          BusRemoved.fromJson(json),
          const BusRemoved(
            busId: testBus1Id,
            lineId: testLine105Id,
            direction: Direction.inbound,
          ),
          reason: name,
        );
      });
    });

    test('writes an unknown reason as an explicit null', () {
      final json = _wire(
        const BusRemoved(
          busId: testBus1Id,
          lineId: testLine105Id,
          direction: Direction.inbound,
        ).toJson(),
      );

      expect(json.containsKey('reason'), isTrue);
      expect(json['reason'], isNull);
    });

    group('throws a FormatException', () {
      final cases = <String, void Function(Map<String, Object?>)>{
        'without busId': (json) => json.remove('busId'),
        'without lineId': (json) => json.remove('lineId'),
        'with an unknown direction': (json) => json['direction'] = 'Norte',
      };
      cases.forEach((name, mutate) {
        test(name, () {
          final json = _decode(_busRemovedJson);
          mutate(json);

          expect(() => BusRemoved.fromJson(json), throwsFormatException);
        });
      });
    });

    test('is equal to an event with the same fields', () {
      final a = BusRemoved.fromJson(_decode(_busRemovedJson));
      final b = BusRemoved.fromJson(_decode(_busRemovedJson));

      expect(a, b);
      expect(a.hashCode, b.hashCode);
      expect(
        a,
        isNot(
          BusRemoved.fromJson(
            _decode(_busRemovedJson)..['reason'] = 'ShiftEnded',
          ),
        ),
      );
    });
  });

  group('LineBusMoved', () {
    const fullJson = '''
{ "busId": "00000000-0000-0000-0000-00000000b001", "lat": -17.3935,
  "lng": -66.157, "speedKmh": 23.4, "heading": 270,
  "recordedAt": "2026-12-03T14:05:10.123Z", "internalNumber": "12",
  "progressM": 1830, "avgSpeedKmh": 18.2, "occupancy": "Seats",
  "routeId": "00000000-0000-0000-0000-0000000a0105" }
''';
    const minimalJson = '''
{ "busId": "00000000-0000-0000-0000-00000000b001", "lat": -17.3935,
  "lng": -66.157, "recordedAt": "2026-12-03T10:05:10.123-04:00" }
''';

    test('parses every field of the contract', () {
      final event = LineBusMoved.fromJson(_decode(fullJson));

      expect(event.busId, testBus1Id);
      expect(event.lat, -17.3935);
      expect(event.lng, -66.157);
      expect(event.speedKmh, 23.4);
      expect(event.heading, 270);
      expect(event.recordedAt, _recordedAt);
      expect(event.internalNumber, '12');
      expect(event.progressM, 1830);
      expect(event.avgSpeedKmh, 18.2);
      expect(event.occupancy, Occupancy.seats);
      expect(event.routeId, _routeId);
    });

    test('parses the event without the optional fields', () {
      final event = LineBusMoved.fromJson(_decode(minimalJson));

      expect(event.recordedAt, _recordedAt);
      expect(event.recordedAt.isUtc, isTrue);
      expect(event.speedKmh, isNull);
      expect(event.heading, isNull);
      expect(event.internalNumber, isNull);
      expect(event.progressM, isNull);
      expect(event.avgSpeedKmh, isNull);
      expect(event.occupancy, isNull);
      expect(event.routeId, isNull);
    });

    test('treats explicit nulls and unknown occupancy as missing', () {
      final event = LineBusMoved.fromJson({
        ..._decode(minimalJson),
        'speedKmh': null,
        'progressM': null,
        'occupancy': 'Unknown',
      });

      expect(event.speedKmh, isNull);
      expect(event.progressM, isNull);
      expect(event.occupancy, isNull);
    });

    test('round-trips and omits the missing optional fields', () {
      final full = _decode(fullJson);
      expect(_wire(LineBusMoved.fromJson(full).toJson()), full);

      final minimal = LineBusMoved.fromJson(_decode(minimalJson)).toJson();
      expect(minimal.keys, ['busId', 'lat', 'lng', 'recordedAt']);
    });

    test('rejects an event without a required field', () {
      expect(
        () => LineBusMoved.fromJson({'busId': testBus1Id, 'lat': -17.39}),
        throwsFormatException,
      );
    });
  });
}
