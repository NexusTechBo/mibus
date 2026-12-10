import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/auth_controller.dart';
import 'package:mibus_chofer/src/auth/token_refresher.dart';
import 'package:mibus_chofer/src/permissions/permission_gateway.dart';
import 'package:mibus_chofer/src/permissions/permission_providers.dart';
import 'package:mibus_chofer/src/shift/shift_controller.dart';
import 'package:mibus_chofer/src/shift/shift_messages.dart';
import 'package:mibus_chofer/src/shift/shift_repository.dart';
import 'package:mibus_chofer/src/shift/start_timings.dart';
import 'package:mibus_chofer/src/tracking/protocol.dart';
import 'package:mibus_chofer/src/tracking/tracking_controller.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../auth/fakes.dart';
import 'shift_harness.dart';

void main() {
  late ShiftHarness harness;
  late ProviderContainer container;
  late List<bool> onShiftHistory;

  setUp(() async {
    harness = ShiftHarness();
    await harness.signIn();
  });

  tearDown(() {
    container.dispose();
    harness.dispose();
  });

  Future<ShiftController> boot() async {
    container = ProviderContainer(overrides: harness.overrides);
    container.read(authControllerProvider);
    await pumpEventQueue();
    expect(container.read(authControllerProvider), isA<SignedIn>());
    onShiftHistory = [];
    container.listen(
      shiftControllerProvider,
      (_, next) => onShiftHistory.add(next.onShift),
      fireImmediately: true,
    );
    container.listen(trackingControllerProvider, (_, _) {});
    await pumpEventQueue();
    return container.read(shiftControllerProvider.notifier);
  }

  ShiftState state() => container.read(shiftControllerProvider);

  List<bool> transitions() => [
    for (final (index, value) in onShiftHistory.indexed)
      if (index == 0 || onShiftHistory[index - 1] != value) value,
  ];

  ShiftRepository repository() => harness.repository;

  Future<StartOutcome> start(
    ShiftController controller, {
    bool takeover = false,
  }) async {
    final outcome = await controller.start(
      busId: 'bus-2',
      direction: Direction.outbound,
      takeover: takeover,
    );
    await pumpEventQueue();
    return outcome;
  }

  group('build', () {
    test('without a shift it stays off shift', () async {
      await boot();

      expect(state().onShift, isFalse);
      expect(harness.bridge.calls, isNot(contains('start')));
    });

    test('adopts the active shift and resumes a stopped service', () async {
      harness.backend.activeShift = shiftJson();
      harness.bridge.running = false;

      await boot();

      expect(state().shift?.id, 'shift-1');
      expect(repository().readSnapshot('driver-1')?.id, 'shift-1');
      expect(harness.bridge.calls, contains('start'));
      expect(container.read(trackingControllerProvider).resumed, isTrue);
    });

    test('a snapshot already ended locally is discarded', () async {
      repository()
        ..saveSnapshot('driver-1', DriverShiftResponse.fromJson(shiftJson()))
        ..savePendingEnd('driver-1', 'shift-1');
      harness.backend.allOffline = true;

      await boot();

      expect(onShiftHistory, everyElement(isFalse));
      expect(repository().readSnapshot('driver-1'), isNull);
    });

    test('a snapshot of another driver is ignored', () async {
      repository().saveSnapshot(
        'driver-2',
        DriverShiftResponse.fromJson(shiftJson()),
      );
      harness.backend.allOffline = true;

      await boot();

      expect(state().onShift, isFalse);
    });

    test('server occupancy newer than the pending mark wins', () async {
      repository().savePendingOccupancy(
        PendingOccupancy(
          shiftId: 'shift-1',
          level: OccupancyLevel.full,
          at: fixedNow.subtract(const Duration(minutes: 10)),
        ),
      );
      harness.backend
        ..activeShift = shiftJson(
          occupancy: occupancyJson(
            'Empty',
            fixedNow.subtract(const Duration(minutes: 2)),
          ),
        )
        ..offline.add(FakeShiftBackend.occupancyPath('shift-1'));

      await boot();

      expect(state().occupancy?.level, Occupancy.empty);
      expect(state().occupancy?.pending, isFalse);
    });
  });

  group('start', () {
    test('keeps tracking while the assignment reloads', () async {
      final controller = await boot();

      final outcome = await start(controller);

      expect(outcome, isA<StartSucceeded>());
      expect(state().shift?.id, 'shift-1');
      expect(state().notice, isNull);
      expect(transitions(), [false, true]);
      expect(harness.bridge.calls, isNot(contains('finish')));
      expect(container.read(trackingControllerProvider).running, isTrue);
      expect(container.read(trackingControllerProvider).resumed, isFalse);
    });

    test(
      'returns as soon as the POST answers, while the service starts',
      () async {
        harness.bridge.running = false;
        final controller = await boot();
        final gate = harness.bridge.startGate = Completer();

        final outcome = await controller.start(
          busId: 'bus-2',
          direction: Direction.outbound,
        );

        expect(outcome, isA<StartSucceeded>());
        expect(state().shift?.id, 'shift-1');
        expect(container.read(trackingControllerProvider).starting, isTrue);
        expect(harness.bridge.calls, isNot(contains('sendNow')));

        gate.complete();
        await pumpEventQueue();

        expect(container.read(trackingControllerProvider).running, isTrue);
        expect(harness.bridge.calls, contains('sendNow'));
      },
    );

    test('ending while the service still starts stops it', () async {
      harness.bridge.running = false;
      final controller = await boot();
      final gate = harness.bridge.startGate = Completer();
      await controller.start(busId: 'bus-2', direction: Direction.outbound);

      final ending = controller.end();
      await pumpEventQueue();
      expect(harness.bridge.calls, isNot(contains('finish')));
      gate.complete();
      await ending;
      await pumpEventQueue();

      expect(harness.bridge.running, isFalse);
      expect(state().onShift, isFalse);
      expect(container.read(trackingControllerProvider).running, isFalse);
    });

    test('bus-in-shift asks for a takeover with the bus and driver', () async {
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          FakeReply.problem(
            409,
            'bus-in-shift',
            extensions: {'internalNumber': '12', 'driverName': 'Ana'},
          );
      final controller = await boot();

      final outcome = await start(controller);

      expect(outcome, isA<StartNeedsTakeover>());
      expect(
        (outcome as StartNeedsTakeover).question,
        'El interno 12 está en turno con Ana. ¿Tomar el bus? Su turno se '
        'cerrará.',
      );
      expect(state().onShift, isFalse);
    });

    test('bus-in-shift again after a takeover is a plain failure', () async {
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          FakeReply.problem(409, 'bus-in-shift');
      final controller = await boot();

      final outcome = await start(controller, takeover: true);

      expect((outcome as StartFailed).message, ShiftNotices.busStillInShift);
      expect(state().onShift, isFalse);
    });

    test(
      'an assignment requested before the POST does not close the new shift',
      () async {
        final controller = await boot();
        final stale = Completer<FakeReply>();
        harness.backend.overrides[FakeShiftBackend.assignmentPath] = (_) {
          harness.backend.overrides.remove(FakeShiftBackend.assignmentPath);
          return stale.future;
        };
        controller.refresh();
        await pumpEventQueue();
        expect(
          harness.backend.callsTo(FakeShiftBackend.assignmentPath),
          hasLength(2),
        );
        final gate = harness.bridge.startGate = Completer();

        final outcome = controller.start(
          busId: 'bus-2',
          direction: Direction.outbound,
        );
        await pumpEventQueue();
        expect(state().shift?.id, 'shift-1');
        stale.complete(
          FakeReply(200, {
            'driver': driverJson(),
            'activeShift': null,
            'suggestedBus': busJson(),
          }),
        );
        await pumpEventQueue();
        gate.complete();

        expect(await outcome, isA<StartSucceeded>());
        await pumpEventQueue();
        expect(state().shift?.id, 'shift-1');
        expect(state().notice, isNull);
        expect(transitions(), [false, true]);
        expect(harness.bridge.calls, isNot(contains('finish')));
        expect(
          harness.backend.callsTo(FakeShiftBackend.assignmentPath),
          hasLength(3),
        );
      },
    );

    test('a pending end still unconfirmed blocks a new start', () async {
      repository().savePendingEnd('driver-1', 'shift-0');
      harness.backend.offline.add(FakeShiftBackend.endPath('shift-0'));
      final controller = await boot();

      final outcome = await start(controller);

      expect(
        (outcome as StartFailed).message,
        'Todavía se está cerrando tu turno anterior. Espera un momento e '
        'intenta de nuevo.',
      );
      expect(harness.backend.callsTo(FakeShiftBackend.startPath), isEmpty);
      expect(repository().readPendingEnd('driver-1'), 'shift-0');
      expect(state().onShift, isFalse);
    });

    test('a pending end is confirmed before starting', () async {
      final endPath = FakeShiftBackend.endPath('shift-0');
      repository().savePendingEnd('driver-1', 'shift-0');
      harness.backend.offline.add(endPath);
      final controller = await boot();
      harness.backend.offline.clear();
      harness.backend.overrides[endPath] = (_) =>
          FakeReply(200, shiftJson(id: 'shift-0', status: 'Ended'));

      final outcome = await start(controller);

      expect(outcome, isA<StartSucceeded>());
      expect(harness.backend.callsTo(endPath), hasLength(2));
      expect(repository().readPendingEnd('driver-1'), isNull);
      expect(state().shift?.id, 'shift-1');
    });

    test('a session ended during the POST does not report success', () async {
      final reply = Completer<FakeReply>();
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          reply.future;
      final controller = await boot();

      final outcome = controller.start(
        busId: 'bus-2',
        direction: Direction.outbound,
      );
      await pumpEventQueue();
      container
          .read(authControllerProvider.notifier)
          .sessionEnded(SessionEndReason.driverSuspended);
      await pumpEventQueue();
      reply.complete(FakeReply(201, shiftJson()));

      expect(
        (await outcome as StartFailed).message,
        ShiftNotices.startInterrupted,
      );
      expect(state().onShift, isFalse);
      expect(repository().readSnapshot('driver-1'), isNull);
      expect(harness.bridge.calls, isNot(contains('start')));
    });

    test('blocked permissions fail before calling MiBus', () async {
      harness.gateway.access = LocationAccess.deniedForever;
      final controller = await boot();

      final outcome = await start(controller);

      expect(outcome, isA<StartFailed>());
      expect((outcome as StartFailed).needsPermissions, isTrue);
      expect(harness.backend.callsTo(FakeShiftBackend.startPath), isEmpty);
    });

    test('bus-unavailable asks to reload the buses', () async {
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          FakeReply.problem(409, 'bus-unavailable');
      final controller = await boot();

      final outcome = await start(controller);

      expect((outcome as StartFailed).reloadBuses, isTrue);
    });

    test('driver-in-shift adopts the shift from the assignment', () async {
      harness.bridge.running = false;
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) {
        harness.backend.activeShift = shiftJson();
        return FakeReply.problem(409, 'driver-in-shift');
      };
      final controller = await boot();

      final outcome = await start(controller);
      await pumpEventQueue();

      expect((outcome as StartFailed).message, ShiftNotices.alreadyInShift);
      expect(state().shift?.id, 'shift-1');
      expect(harness.bridge.calls, contains('start'));
    });
  });

  group('timings', () {
    Future<ShiftController> bootWithPermissions() async {
      final controller = await boot();
      await container.read(permissionSummaryProvider.future);
      return controller;
    }

    test('records each step of the last start with the clock', () async {
      harness.bridge.running = false;
      final controller = await bootWithPermissions();
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) {
        harness.clock.advance(const Duration(milliseconds: 180));
        harness.backend.activeShift = shiftJson();
        return FakeReply(201, shiftJson());
      };
      final gate = harness.bridge.startGate = Completer();

      await controller.start(busId: 'bus-2', direction: Direction.outbound);
      harness.clock.advance(const Duration(milliseconds: 900));
      gate.complete();
      await pumpEventQueue();
      harness.clock.advance(const Duration(milliseconds: 1200));
      harness.bridge.emit(
        StatusMessage(
          TrackingStatus(
            state: TrackingState.sharing,
            sessionId: 'session-1',
            startedAt: fixedNow,
          ),
        ),
      );
      await pumpEventQueue();

      final timings = container.read(startTimingsProvider)!;
      expect(timings.permissions, Duration.zero);
      expect(timings.openShift, const Duration(milliseconds: 180));
      expect(timings.toEnRoute, const Duration(milliseconds: 180));
      expect(timings.serviceStart, const Duration(milliseconds: 900));
      expect(timings.firstStatus, const Duration(milliseconds: 2100));

      harness.clock.advance(const Duration(seconds: 5));
      harness.bridge.emit(
        StatusMessage(
          TrackingStatus(
            state: TrackingState.offline,
            sessionId: 'session-1',
            startedAt: fixedNow,
          ),
        ),
      );
      await pumpEventQueue();

      expect(
        container.read(startTimingsProvider)?.firstStatus,
        const Duration(milliseconds: 2100),
      );
    });

    test('a failed start keeps the previous timings', () async {
      final controller = await bootWithPermissions();
      await start(controller);
      final previous = container.read(startTimingsProvider);
      harness.backend.overrides[FakeShiftBackend.startPath] = (_) =>
          FakeReply.problem(409, 'bus-unavailable');
      container.read(shiftControllerProvider.notifier).closedByServer();

      await start(controller);

      expect(container.read(startTimingsProvider), same(previous));
    });
  });

  group('occupancy', () {
    setUp(() => harness.backend.activeShift = shiftJson());

    test('a confirmed mark is no longer pending', () async {
      final controller = await boot();

      await controller.setOccupancy(Occupancy.seats);

      expect(state().occupancy?.level, Occupancy.seats);
      expect(state().occupancy?.pending, isFalse);
      expect(state().occupancy?.at, fixedNow);
      expect(repository().readPendingOccupancy(), isNull);
    });

    test('without signal it stays pending and retryPending sends it', () async {
      final path = FakeShiftBackend.occupancyPath('shift-1');
      harness.backend.offline.add(path);
      final controller = await boot();

      await controller.setOccupancy(Occupancy.full);

      expect(state().occupancy?.pending, isTrue);
      expect(repository().readPendingOccupancy()?.level, OccupancyLevel.full);

      harness.backend.offline.clear();
      await controller.retryPending();

      expect(state().occupancy?.pending, isFalse);
      expect(repository().readPendingOccupancy(), isNull);
      expect(harness.backend.callsTo(path), hasLength(2));
    });

    test('a rejected mark is dropped instead of retried forever', () async {
      harness.backend.overrides[FakeShiftBackend.occupancyPath('shift-1')] = (
        _,
      ) => FakeReply.problem(400, 'validation');
      final controller = await boot();

      await controller.setOccupancy(Occupancy.full);

      expect(repository().readPendingOccupancy(), isNull);
    });

    test('a 422 also drops the mark', () async {
      final path = FakeShiftBackend.occupancyPath('shift-1');
      harness.backend.overrides[path] = (_) =>
          FakeReply.problem(422, 'validation');
      final controller = await boot();

      await controller.setOccupancy(Occupancy.full);
      await controller.retryPending();

      expect(repository().readPendingOccupancy(), isNull);
      expect(harness.backend.callsTo(path), hasLength(1));
    });

    test('a 429 keeps the mark to retry later', () async {
      harness.backend.overrides[FakeShiftBackend.occupancyPath('shift-1')] = (
        _,
      ) => FakeReply.problem(429, 'too-many-requests');
      final controller = await boot();

      await controller.setOccupancy(Occupancy.full);

      expect(repository().readPendingOccupancy()?.level, OccupancyLevel.full);
      expect(state().occupancy?.pending, isTrue);
    });

    test('a pending mark older than 20 minutes is dropped, not sent', () async {
      final path = FakeShiftBackend.occupancyPath('shift-1');
      harness.backend.offline.add(path);
      final controller = await boot();
      await controller.setOccupancy(Occupancy.full);
      harness.backend.offline.clear();
      harness.clock.advance(const Duration(minutes: 21));

      await controller.retryPending();

      expect(harness.backend.callsTo(path), hasLength(1));
      expect(repository().readPendingOccupancy(), isNull);
      expect(state().occupancy, isNull);
    });

    test('a stale pending mark in storage is dropped when opening', () async {
      final path = FakeShiftBackend.occupancyPath('shift-1');
      repository().savePendingOccupancy(
        PendingOccupancy(
          shiftId: 'shift-1',
          level: OccupancyLevel.full,
          at: fixedNow.subtract(const Duration(minutes: 25)),
        ),
      );

      await boot();

      expect(state().occupancy, isNull);
      expect(repository().readPendingOccupancy(), isNull);
      expect(harness.backend.callsTo(path), isEmpty);
    });

    test('a mark is stale after 20 minutes', () {
      final mark = OccupancyMark(
        shiftId: 'shift-1',
        level: Occupancy.full,
        at: fixedNow,
      );

      expect(mark.isStale(fixedNow.add(const Duration(minutes: 20))), isFalse);
      expect(
        mark.isStale(fixedNow.add(const Duration(minutes: 20, seconds: 1))),
        isTrue,
      );
    });
  });

  group('switch direction', () {
    setUp(() => harness.backend.activeShift = shiftJson());

    test('switches to the other direction and marks Vacío', () async {
      final controller = await boot();

      final error = await controller.switchDirection();
      await pumpEventQueue();

      expect(error, isNull);
      expect(state().shift?.currentTrip?.direction, Direction.inbound);
      expect(state().shift?.currentTrip?.sequence, 4);
      expect(state().occupancy?.level, Occupancy.empty);
      expect(harness.bridge.calls, contains('sendNow'));
    });

    test('a conflict already resolved by the server is not repeated', () async {
      final path = FakeShiftBackend.switchPath('shift-1');
      harness.backend.overrides[path] = (_) {
        harness.backend.activeShift = shiftJson(
          trip: tripJson(id: 'trip-4', sequence: 4, direction: 'Inbound'),
        );
        return FakeReply.problem(409, 'conflict');
      };
      final controller = await boot();

      final error = await controller.switchDirection();

      expect(error, isNull);
      expect(harness.backend.callsTo(path), hasLength(1));
      expect(
        harness.backend.callsTo('GET /driver/shifts/shift-1'),
        hasLength(1),
      );
      expect(state().shift?.currentTrip?.id, 'trip-4');
    });

    test('a shift closed meanwhile returns the closed notice', () async {
      harness.backend.overrides[FakeShiftBackend.switchPath('shift-1')] = (_) =>
          FakeReply(200, shiftJson(status: 'ForceClosed'));
      final controller = await boot();

      final error = await controller.switchDirection();

      expect(error, ShiftNotices.shiftClosed);
      expect(state().onShift, isFalse);
      expect(state().notice, ShiftNotices.shiftClosed);
      expect(harness.bridge.calls, contains('finish'));
    });
  });

  group('end', () {
    setUp(() => harness.backend.activeShift = shiftJson());

    test(
      'a confirmed end leaves nothing pending and does not reopen',
      () async {
        final controller = await boot();
        onShiftHistory.clear();

        await controller.end();
        await pumpEventQueue();

        expect(state().onShift, isFalse);
        expect(state().notice, isNull);
        expect(transitions(), [true, false]);
        expect(repository().readPendingEnd('driver-1'), isNull);
        expect(repository().readSnapshot('driver-1'), isNull);
      },
    );

    test('a server error keeps pendingEnd and the notice', () async {
      harness.backend.overrides[FakeShiftBackend.endPath('shift-1')] = (_) =>
          const FakeReply(503);
      final controller = await boot();

      await controller.end();
      await pumpEventQueue();

      expect(state().onShift, isFalse);
      expect(state().notice, ShiftNotices.endPending);
      expect(repository().readPendingEnd('driver-1'), 'shift-1');
      expect(onShiftHistory.last, isFalse);
    });

    test('a shift already closed on the server counts as ended', () async {
      harness.backend.overrides[FakeShiftBackend.endPath('shift-1')] = (_) =>
          FakeReply.problem(409, 'shift-closed');
      final controller = await boot();

      await controller.end();

      expect(state().notice, isNull);
      expect(repository().readPendingEnd('driver-1'), isNull);
    });
  });

  test('clearPendingEnd only removes the matching shift', () {
    container = ProviderContainer();
    repository().savePendingEnd('driver-1', 'shift-2');

    repository().clearPendingEnd('shift-1');
    expect(repository().readPendingEnd('driver-1'), 'shift-2');

    repository().clearPendingEnd('shift-2');
    expect(repository().readPendingEnd('driver-1'), isNull);
  });

  test('closedByServer without a shift does nothing', () async {
    final controller = await boot();

    controller.closedByServer();

    expect(state().notice, isNull);
    expect(harness.bridge.calls, isNot(contains('finish')));
  });
}
