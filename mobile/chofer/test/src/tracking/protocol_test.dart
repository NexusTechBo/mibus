import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_core/api.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _t0 = DateTime.utc(2026, 12, 3, 14, 5, 10);

Object? _acrossChannel(Object? value) => switch (value) {
  final Map<Object?, Object?> map => <Object?, Object?>{
    for (final MapEntry(:key, :value) in map.entries)
      key: _acrossChannel(value),
  },
  final List<Object?> list => <Object?>[
    for (final item in list) _acrossChannel(item),
  ],
  _ => value,
};

TrackingStatus _fullStatus() => TrackingStatus(
  state: TrackingState.offline,
  sessionId: _sessionId,
  startedAt: _t0,
  lastFixAt: _t0.add(const Duration(minutes: 5)),
  lastAccuracyM: 7.5,
  lastConfirmedAt: _t0.add(const Duration(minutes: 4)),
  pending: 37,
  neighbors: BusNeighbors(
    ahead: const BusNeighbor(
      busId: 'bus-12',
      internalNumber: '12',
      gapM: 1800,
      gapMinutes: 6,
    ),
    behind: null,
    computedAt: _t0.add(const Duration(minutes: 4)),
  ),
  progress: BusProgress(
    tripId: 'trip-1',
    progressM: 6200,
    routeLengthM: 10000,
    recordedAt: _t0.add(const Duration(minutes: 4)),
  ),
  enqueued: 120,
  confirmed: 83,
  discardedInaccurate: 4,
  discardedInvalid: 2,
  discardedNoShift: 1,
  droppedOverflow: 3,
  gpsRestarts: 5,
  lastError: 'Sin conexión · reintento en 8 s',
  lastErrorAt: _t0.add(const Duration(minutes: 5)),
);

void _expectSameStatus(TrackingStatus actual, TrackingStatus expected) {
  expect(actual.toMap(), expected.toMap());
}

void main() {
  group('StatusMessage', () {
    test('round-trips every field', () {
      final status = _fullStatus();

      final decoded = ServiceMessage.fromMap(StatusMessage(status).toMap());

      expect(decoded, isA<StatusMessage>());
      final read = (decoded! as StatusMessage).status;
      expect(read.state, TrackingState.offline);
      expect(read.sessionId, _sessionId);
      expect(read.startedAt, _t0);
      expect(read.startedAt.isUtc, isTrue);
      expect(read.lastFixAt, status.lastFixAt);
      expect(read.lastAccuracyM, 7.5);
      expect(read.lastConfirmedAt, status.lastConfirmedAt);
      expect(read.pending, 37);
      expect(read.neighbors?.ahead?.internalNumber, '12');
      expect(read.neighbors?.ahead?.gapMinutes, 6);
      expect(read.neighbors?.behind, isNull);
      expect(read.progress?.tripId, 'trip-1');
      expect(read.progress?.progressM, 6200);
      expect(read.enqueued, 120);
      expect(read.confirmed, 83);
      expect(read.discardedInaccurate, 4);
      expect(read.discardedInvalid, 2);
      expect(read.discardedNoShift, 1);
      expect(read.droppedOverflow, 3);
      expect(read.gpsRestarts, 5);
      expect(read.lastError, 'Sin conexión · reintento en 8 s');
      expect(read.lastErrorAt, status.lastErrorAt);
      _expectSameStatus(read, status);
    });

    test('survives the maps the platform channel delivers', () {
      final status = _fullStatus();
      final delivered = _acrossChannel(
        jsonDecode(jsonEncode(StatusMessage(status).toMap())),
      );

      final decoded = ServiceMessage.fromMap(delivered);

      _expectSameStatus((decoded! as StatusMessage).status, status);
    });

    test('round-trips a minimal status with defaults', () {
      final status = TrackingStatus(
        state: TrackingState.starting,
        sessionId: _sessionId,
        startedAt: _t0,
      );

      final read =
          (ServiceMessage.fromMap(StatusMessage(status).toMap())!
                  as StatusMessage)
              .status;

      expect(read.lastFixAt, isNull);
      expect(read.lastAccuracyM, isNull);
      expect(read.neighbors, isNull);
      expect(read.progress, isNull);
      expect(read.pending, 0);
      expect(read.lastError, isNull);
      _expectSameStatus(read, status);
    });

    for (final state in TrackingState.values) {
      test('round-trips the ${state.name} state', () {
        final status = TrackingStatus(
          state: state,
          sessionId: _sessionId,
          startedAt: _t0,
        );

        final read =
            (ServiceMessage.fromMap(StatusMessage(status).toMap())!
                    as StatusMessage)
                .status;

        expect(read.state, state);
      });
    }

    test('drops a malformed progress instead of the whole status', () {
      final map = StatusMessage(_fullStatus()).toMap();
      (map['status']! as Map<String, Object?>)['progress'] = {'tripId': 3};

      final read = (ServiceMessage.fromMap(map)! as StatusMessage).status;

      expect(read.progress, isNull);
      expect(read.pending, 37);
    });

    test('ignores a status without state, session or start time', () {
      for (final field in ['state', 'sessionId', 'startedAt']) {
        final map = StatusMessage(_fullStatus()).toMap();
        (map['status']! as Map<String, Object?>).remove(field);

        expect(ServiceMessage.fromMap(map), isNull, reason: field);
      }
    });

    test('ignores an unknown state', () {
      final map = StatusMessage(_fullStatus()).toMap();
      (map['status']! as Map<String, Object?>)['state'] = 'teleporting';

      expect(ServiceMessage.fromMap(map), isNull);
    });

    test('ignores a status that is not an object', () {
      expect(
        ServiceMessage.fromMap({'type': 'status', 'v': 1, 'status': 'x'}),
        isNull,
      );
    });
  });

  group('StoppedMessage', () {
    for (final reason in StopReason.values) {
      test('round-trips ${reason.name}', () {
        final decoded = ServiceMessage.fromMap(
          _acrossChannel(StoppedMessage(reason).toMap()),
        );

        expect(decoded, isA<StoppedMessage>());
        expect((decoded! as StoppedMessage).reason, reason);
      });
    }

    test('ignores an unknown reason', () {
      expect(
        ServiceMessage.fromMap({'type': 'stopped', 'v': 1, 'reason': 'x'}),
        isNull,
      );
    });
  });

  group('UiMessage', () {
    test('round-trips requestStatus', () {
      final decoded = UiMessage.fromMap(
        _acrossChannel(const RequestStatusMessage().toMap()),
      );

      expect(decoded, isA<RequestStatusMessage>());
    });

    test('round-trips finish', () {
      final decoded = UiMessage.fromMap(
        _acrossChannel(const FinishMessage().toMap()),
      );

      expect(decoded, isA<FinishMessage>());
    });

    test('round-trips sendNow', () {
      final decoded = UiMessage.fromMap(
        _acrossChannel(const SendNowMessage().toMap()),
      );

      expect(decoded, isA<SendNowMessage>());
      expect(const SendNowMessage().toMap(), {'type': 'sendNow', 'v': 1});
      expect(UiMessage.fromMap({'type': 'sendNow', 'v': 2}), isNull);
      expect(ServiceMessage.fromMap(const SendNowMessage().toMap()), isNull);
    });

    test('messages carry a type and version 1', () {
      expect(const FinishMessage().toMap(), {'type': 'finish', 'v': 1});
      expect(const RequestStatusMessage().toMap(), {
        'type': 'requestStatus',
        'v': 1,
      });
      expect(const StoppedMessage(StopReason.ended).toMap(), {
        'type': 'stopped',
        'v': 1,
        'reason': 'ended',
      });
    });
  });

  group('unknown messages', () {
    test('a service message with another version is ignored', () {
      final map = StatusMessage(_fullStatus()).toMap()..['v'] = 2;

      expect(ServiceMessage.fromMap(map), isNull);
      expect(
        ServiceMessage.fromMap(
          const StoppedMessage(StopReason.ended).toMap()..['v'] = 0,
        ),
        isNull,
      );
    });

    test('a UI message with another version is ignored', () {
      expect(UiMessage.fromMap({'type': 'finish', 'v': 2}), isNull);
      expect(UiMessage.fromMap({'type': 'requestStatus', 'v': '1'}), isNull);
    });

    test('a message without version is ignored', () {
      expect(UiMessage.fromMap({'type': 'finish'}), isNull);
      expect(
        ServiceMessage.fromMap({'type': 'stopped', 'reason': 'ended'}),
        isNull,
      );
    });

    test('an unknown type is ignored', () {
      expect(ServiceMessage.fromMap({'type': 'hello', 'v': 1}), isNull);
      expect(UiMessage.fromMap({'type': 'hello', 'v': 1}), isNull);
    });

    test('a message of the other direction is ignored', () {
      expect(ServiceMessage.fromMap(const FinishMessage().toMap()), isNull);
      expect(
        UiMessage.fromMap(const StoppedMessage(StopReason.ended).toMap()),
        isNull,
      );
    });

    test('data that is not a map is ignored', () {
      for (final data in [null, 'finish', 1, <Object?>[]]) {
        expect(ServiceMessage.fromMap(data), isNull);
        expect(UiMessage.fromMap(data), isNull);
      }
    });
  });

  test('copyWith keeps the session and start time', () {
    final status = _fullStatus().copyWith(state: TrackingState.sharing);

    expect(status.state, TrackingState.sharing);
    expect(status.sessionId, _sessionId);
    expect(status.startedAt, _t0);
    expect(status.pending, 37);
  });
}
