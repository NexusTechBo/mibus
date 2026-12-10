import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';

void main() {
  group('ReconnectPolicy', () {
    const policy = ReconnectPolicy();

    test('waits 1, 2, 5, 10, 20 and 30 s for the first attempts', () {
      expect(
        [for (var i = 0; i < 6; i++) policy.delayFor(i).inSeconds],
        [1, 2, 5, 10, 20, 30],
      );
    });

    test('never retries immediately so the network can come back', () {
      expect(
        policy.delayFor(0),
        greaterThanOrEqualTo(const Duration(seconds: 1)),
      );
    });

    test('waits 30 s for every attempt after the first six', () {
      for (final attempt in [6, 7, 10, 100, 100000]) {
        expect(
          policy.delayFor(attempt),
          const Duration(seconds: 30),
          reason: 'attempt $attempt',
        );
      }
    });

    test('throws a RangeError for a negative attempt', () {
      expect(() => policy.delayFor(-1), throwsRangeError);
    });

    test('uses custom delays when given', () {
      const custom = ReconnectPolicy(
        initialDelays: [Duration(milliseconds: 100)],
        steadyDelay: Duration(seconds: 1),
      );

      expect(custom.delayFor(0), const Duration(milliseconds: 100));
      expect(custom.delayFor(1), const Duration(seconds: 1));
      expect(custom.delayFor(50), const Duration(seconds: 1));
    });

    test('uses only the steady delay without initial delays', () {
      const steady = ReconnectPolicy(initialDelays: []);

      expect(steady.delayFor(0), const Duration(seconds: 30));
    });
  });

  group('RealtimeException', () {
    test('treats a HubException with invalid-batch: as an invalid payload', () {
      const error = RealtimeException(
        'Falló SendPositions',
        null,
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server. HubException: invalid-batch: El lote está vacío',
      );

      expect(error.isInvalidPayload, isTrue);
    });

    test('does not treat a HubException without the marker as invalid', () {
      const error = RealtimeException(
        'Falló SendPositions',
        null,
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server. HubException: El lote está vacío',
      );

      expect(error.isInvalidPayload, isFalse);
    });

    test('does not treat an authorization error as invalid', () {
      const error = RealtimeException(
        'Falló SendPositions',
        null,
        "Failed to invoke 'SendPositions' because user is unauthorized",
      );

      expect(error.isInvalidPayload, isFalse);
    });

    test('does not treat a generic server error as invalid', () {
      const error = RealtimeException(
        'Falló SendPositions',
        null,
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server.',
      );

      expect(error.isInvalidPayload, isFalse);
    });

    test('does not treat a connection error as invalid', () {
      const error = RealtimeException('No se pudo conectar al hub');

      expect(error.serverError, isNull);
      expect(error.isInvalidPayload, isFalse);
      expect(error.isNoActiveShift, isFalse);
    });

    test('treats a HubException with no-active-shift: as a closed shift', () {
      const error = RealtimeException(
        'Falló SendPositions',
        null,
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server. HubException: no-active-shift: El chofer no tiene un '
            'turno activo',
      );

      expect(error.isNoActiveShift, isTrue);
      expect(error.isInvalidPayload, isFalse);
    });

    test('does not treat an invalid batch as a closed shift', () {
      const error = RealtimeException(
        'Falló SendPositions',
        null,
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server. HubException: invalid-batch: El lote está vacío',
      );

      expect(error.isNoActiveShift, isFalse);
    });

    test('does not treat a generic server error as a closed shift', () {
      const error = RealtimeException(
        'Falló SendPositions',
        null,
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server. HubException: no active shift',
      );

      expect(error.isNoActiveShift, isFalse);
    });

    test('includes the cause in its description', () {
      expect(
        const RealtimeException('Falló JoinLine').toString(),
        'RealtimeException: Falló JoinLine',
      );
      expect(
        const RealtimeException('Falló JoinLine', 'socket cerrado').toString(),
        'Falló JoinLine (socket cerrado)',
      );
    });
  });
}
