import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/lines/live_line_state.dart';

import '../fakes.dart';

final _t0 = DateTime.utc(2026, 12, 10, 14);

LineBusMoved _moved({
  String busId = bus27,
  int seconds = 10,
  int? progressM = 2700,
  String? internalNumber,
  Occupancy? occupancy,
}) => LineBusMoved(
  busId: busId,
  lat: -17.391,
  lng: -66.151,
  recordedAt: _t0.add(Duration(seconds: seconds)),
  speedKmh: 22,
  internalNumber: internalNumber,
  progressM: progressM,
  occupancy: occupancy,
  routeId: routeOut,
);

void main() {
  Duration noAge(DateTime _) => Duration.zero;

  group('LiveLineState', () {
    test('a snapshot dates each bus by its age on the server clock', () {
      final state = LiveLineState.empty.applySnapshot(
        [busMovedFixture()],
        receivedAt: const Duration(seconds: 100),
        ageOf: (_) => const Duration(seconds: 30),
      );

      expect(state.hasSnapshot, isTrue);
      expect(state.buses[bus27]!.updatedAt, const Duration(seconds: 70));
      expect(state.buses[bus27]!.plate, '2145-KRT');
    });

    test('an event keeps the plate and number and replaces the rest', () {
      final state = LiveLineState.empty
          .applySnapshot(
            [busMovedFixture()],
            receivedAt: Duration.zero,
            ageOf: noAge,
          )
          .applyLineBusMoved(_moved(), receivedAt: const Duration(seconds: 10));

      final bus = state.buses[bus27]!;
      expect(bus.plate, '2145-KRT');
      expect(bus.internalNumber, '27');
      expect(bus.progressM, 2700);
      expect(bus.occupancy, isNull);
      expect(bus.avgSpeedKmh, isNull);
      expect(bus.updatedAt, const Duration(seconds: 10));
    });

    test('ignores events with the same or an older recordedAt', () {
      final base = LiveLineState.empty.applyLineBusMoved(
        _moved(seconds: 10),
        receivedAt: Duration.zero,
      );

      expect(
        identical(
          base.applyLineBusMoved(
            _moved(seconds: 10),
            receivedAt: Duration.zero,
          ),
          base,
        ),
        isTrue,
      );
      expect(
        identical(
          base.applyLineBusMoved(_moved(seconds: 5), receivedAt: Duration.zero),
          base,
        ),
        isTrue,
      );
    });

    test('a snapshot does not overwrite a newer event', () {
      final state = LiveLineState.empty
          .applyLineBusMoved(
            _moved(seconds: 10),
            receivedAt: const Duration(seconds: 1),
          )
          .applySnapshot(
            [busMovedFixture(recordedAt: _t0)],
            receivedAt: const Duration(seconds: 2),
            ageOf: noAge,
          );

      expect(state.buses[bus27]!.progressM, 2700);
      expect(
        state.buses[bus27]!.recordedAt,
        _t0.add(const Duration(seconds: 10)),
      );
    });

    test('a snapshot drops buses it does not list unless they just moved', () {
      final state = LiveLineState.empty
          .applyLineBusMoved(_moved(busId: 'old'), receivedAt: Duration.zero)
          .applyLineBusMoved(
            _moved(busId: 'recent'),
            receivedAt: const Duration(seconds: 55),
          )
          .applySnapshot(
            [busMovedFixture(busId: bus08)],
            receivedAt: const Duration(seconds: 60),
            ageOf: noAge,
          );

      expect(state.buses.keys, unorderedEquals([bus08, 'recent']));
    });

    test('removes a bus', () {
      final state = LiveLineState.empty
          .applyLineBusMoved(_moved(), receivedAt: Duration.zero)
          .remove(bus27);

      expect(state.buses, isEmpty);
      expect(identical(state.remove(bus27), state), isTrue);
    });

    test('accepts the full BusMoved of an older server', () {
      final state = LiveLineState.empty.applyBusMoved(
        busMovedFixture(),
        receivedAt: const Duration(seconds: 3),
      );

      expect(state.buses[bus27]!.plate, '2145-KRT');
      expect(state.buses[bus27]!.updatedAt, const Duration(seconds: 3));
    });

    test('a snapshot with the same recordedAt fills plate and number', () {
      final state = LiveLineState.empty
          .applyLineBusMoved(_moved(seconds: 0), receivedAt: Duration.zero)
          .applySnapshot(
            [busMovedFixture(recordedAt: _t0)],
            receivedAt: const Duration(seconds: 1),
            ageOf: noAge,
          );

      final bus = state.buses[bus27]!;
      expect(bus.plate, '2145-KRT');
      expect(bus.internalNumber, '27');
      expect(bus.progressM, 2700);
    });

    test('dates an event by its recordedAt on the server clock', () {
      final state = LiveLineState.empty.applyLineBusMoved(
        _moved(),
        receivedAt: const Duration(seconds: 100),
        ageOf: (_) => const Duration(seconds: 8),
      );

      expect(state.buses[bus27]!.updatedAt, const Duration(seconds: 92));
    });

    test('an event without progress does not keep the old one', () {
      final state = LiveLineState.empty
          .applyLineBusMoved(_moved(seconds: 1), receivedAt: Duration.zero)
          .applyLineBusMoved(
            _moved(seconds: 2, progressM: null),
            receivedAt: Duration.zero,
          );

      expect(state.buses[bus27]!.progressM, isNull);
    });
  });
}
