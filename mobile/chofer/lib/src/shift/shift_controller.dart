import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../app/providers.dart';
import '../auth/auth_controller.dart';
import '../auth/token_refresher.dart';
import '../permissions/permission_providers.dart';
import '../tracking/tracking_controller.dart';
import 'assignment_provider.dart';
import 'shift_format.dart';
import 'shift_messages.dart';
import 'shift_repository.dart';
import 'start_timings.dart';

final class OccupancyMark {
  const OccupancyMark({
    required this.shiftId,
    required this.level,
    required this.at,
    this.pending = false,
  });

  static const Duration staleAfter = Duration(minutes: 20);

  final String shiftId;

  final Occupancy level;

  final DateTime at;

  final bool pending;

  bool isStale(DateTime now) => now.toUtc().difference(at.toUtc()) > staleAfter;

  OccupancyMark sent() =>
      OccupancyMark(shiftId: shiftId, level: level, at: at, pending: false);
}

final class ShiftState {
  const ShiftState({
    this.shift,
    this.occupancy,
    this.notice,
    this.ending = false,
  });

  final DriverShiftResponse? shift;

  final OccupancyMark? occupancy;

  final String? notice;

  final bool ending;

  bool get onShift => shift != null;

  ShiftState copyWith({
    Object? shift = _keep,
    Object? occupancy = _keep,
    Object? notice = _keep,
    bool? ending,
  }) => ShiftState(
    shift: identical(shift, _keep) ? this.shift : shift as DriverShiftResponse?,
    occupancy: identical(occupancy, _keep)
        ? this.occupancy
        : occupancy as OccupancyMark?,
    notice: identical(notice, _keep) ? this.notice : notice as String?,
    ending: ending ?? this.ending,
  );
}

const Object _keep = Object();

sealed class StartOutcome {
  const StartOutcome();
}

final class StartSucceeded extends StartOutcome {
  const StartSucceeded();
}

final class StartNeedsTakeover extends StartOutcome {
  const StartNeedsTakeover({this.internalNumber, this.driverName});

  final String? internalNumber;

  final String? driverName;

  String get question =>
      takeoverQuestion(internalNumber: internalNumber, driverName: driverName);
}

final class StartFailed extends StartOutcome {
  const StartFailed(
    this.message, {
    this.reloadBuses = false,
    this.needsPermissions = false,
  });

  final String message;

  final bool reloadBuses;

  final bool needsPermissions;
}

final shiftControllerProvider = NotifierProvider<ShiftController, ShiftState>(
  ShiftController.new,
);

final class ShiftController extends Notifier<ShiftState> {
  String? _driverId;
  bool _resumeTrackingOnNextCheck = false;
  bool _retrying = false;
  bool _ending = false;

  ShiftRepository get _repository => ref.read(shiftRepositoryProvider);

  DateTime _now() => ref.read(clockProvider)().toUtc();

  @override
  ShiftState build() {
    final auth = ref.watch(authControllerProvider);
    if (auth is! SignedIn) {
      _driverId = null;
      return const ShiftState();
    }
    final driverId = auth.session.driverId;
    _driverId = driverId;
    final repository = ref.read(shiftRepositoryProvider);
    var shift = repository.readSnapshot(driverId);
    if (shift != null && shift.id == repository.readPendingEnd(driverId)) {
      repository.clearSnapshot();
      shift = null;
    }
    _resumeTrackingOnNextCheck = true;
    ref.listen(assignmentProvider, _onAssignment);
    unawaited(Future.microtask(_afterBuild));
    return ShiftState(
      shift: shift,
      occupancy: shift == null ? null : _occupancyFor(shift, null),
    );
  }

  void onResume() {
    if (_driverId == null) return;
    _resumeTrackingOnNextCheck = true;
    ref.invalidate(assignmentProvider);
    unawaited(retryPending());
  }

  void refresh() {
    if (_driverId == null) return;
    ref.invalidate(assignmentProvider);
  }

  void clearNotice() {
    if (state.notice != null) state = state.copyWith(notice: null);
  }

  Future<StartOutcome> start({
    required String busId,
    required Direction direction,
    bool takeover = false,
  }) async {
    final driverId = _driverId;
    if (driverId == null) return const StartFailed('Vuelve a iniciar sesión.');
    if (_ending) return const StartFailed(ShiftNotices.previousStillEnding);
    final timings = ref.read(startTimingsProvider.notifier)..begin();
    final startedAt = _now();
    final pendingEnd = _repository.readPendingEnd(driverId);
    if (pendingEnd != null && !await _confirmEnd(pendingEnd)) {
      return const StartFailed(ShiftNotices.previousStillEnding);
    }
    if (!ref.mounted || _driverId != driverId) {
      return const StartFailed(ShiftNotices.startInterrupted);
    }
    final permissionsAt = _now();
    final summary = await ref
        .read(permissionSummaryProvider.notifier)
        .refresh();
    timings.permissions(_now().difference(permissionsAt));
    if (summary == null) {
      return const StartFailed(
        'No se pudo revisar los permisos de ubicación. Intenta de nuevo.',
      );
    }
    if (summary.blockingReason case final reason?) {
      return StartFailed(reason, needsPermissions: true);
    }
    final DriverShiftResponse shift;
    final openShiftAt = _now();
    try {
      shift = await _repository.start(
        busId: busId,
        direction: direction,
        takeover: takeover,
      );
    } on SessionEndedException catch (ended) {
      return StartFailed(ended.reason.message);
    } on ApiProblem catch (problem) {
      return switch (problem.type) {
        ShiftProblemTypes.busInShift when !takeover => StartNeedsTakeover(
          internalNumber: problem.stringExtension('internalNumber'),
          driverName: problem.stringExtension('driverName'),
        ),
        ShiftProblemTypes.busInShift => const StartFailed(
          ShiftNotices.busStillInShift,
        ),
        ShiftProblemTypes.driverInShift => _openExistingShift(),
        ShiftProblemTypes.busUnavailable => StartFailed(
          shiftProblemMessage(problem),
          reloadBuses: true,
        ),
        _ => StartFailed(shiftProblemMessage(problem)),
      };
    }
    if (!ref.mounted || _driverId != driverId) {
      return const StartFailed(ShiftNotices.startInterrupted);
    }
    timings.openShift(_now().difference(openShiftAt));
    _repository
      ..saveSnapshot(driverId, shift)
      ..clearPendingOccupancy();
    _resumeTrackingOnNextCheck = false;
    state = ShiftState(shift: shift, occupancy: _occupancyFor(shift, null));
    timings.reachedEnRoute(_now().difference(startedAt));
    ref.invalidate(assignmentProvider);
    unawaited(ref.read(trackingControllerProvider.notifier).start());
    return const StartSucceeded();
  }

  Future<String?> switchDirection() async {
    final driverId = _driverId;
    final shift = state.shift;
    if (driverId == null || shift == null || state.ending) return null;
    final next = otherDirection(
      shift.currentTrip?.direction ?? Direction.inbound,
    );
    DriverShiftResponse updated;
    try {
      updated = await _switchOrReload(shift.id, next);
    } on SessionEndedException catch (ended) {
      return ended.reason.message;
    } on ApiProblem catch (problem) {
      if (problem.hasType(ShiftProblemTypes.shiftClosed)) {
        closedByServer();
      }
      return shiftProblemMessage(problem);
    }
    if (!ref.mounted || state.shift?.id != shift.id) return null;
    if (updated.status != ShiftStatus.active) {
      closedByServer();
      return ShiftNotices.shiftClosed;
    }
    _repository.saveSnapshot(driverId, updated);
    state = state.copyWith(shift: updated);
    ref.invalidate(assignmentProvider);
    ref.read(trackingControllerProvider.notifier).sendNow();
    unawaited(setOccupancy(Occupancy.empty));
    return null;
  }

  Future<void> setOccupancy(Occupancy level) async {
    final shift = state.shift;
    if (shift == null || state.ending) return;
    final mark = OccupancyMark(
      shiftId: shift.id,
      level: level,
      at: _now(),
      pending: true,
    );
    _repository.savePendingOccupancy(
      PendingOccupancy(shiftId: shift.id, level: levelOf(level), at: mark.at),
    );
    state = state.copyWith(occupancy: mark);
    await _sendOccupancy(mark);
  }

  Future<void> end() async {
    final driverId = _driverId;
    final shift = state.shift;
    if (driverId == null || shift == null || _ending) return;
    _ending = true;
    _repository.savePendingEnd(driverId, shift.id);
    state = state.copyWith(ending: true);
    try {
      final results = await (
        ref.read(trackingControllerProvider.notifier).finish(),
        _confirmEnd(shift.id),
      ).wait;
      final confirmed = results.$2;
      _repository
        ..clearSnapshot()
        ..clearPendingOccupancy();
      if (!ref.mounted) return;
      state = ShiftState(notice: confirmed ? null : ShiftNotices.endPending);
      ref.invalidate(assignmentProvider);
    } finally {
      _ending = false;
    }
  }

  void closedByServer({bool stopTracking = true, bool refetch = true}) {
    if (state.shift == null || _ending) return;
    _repository
      ..clearSnapshot()
      ..clearPendingOccupancy();
    state = const ShiftState(notice: ShiftNotices.shiftClosed);
    if (stopTracking) {
      unawaited(ref.read(trackingControllerProvider.notifier).finish());
    }
    if (refetch) ref.invalidate(assignmentProvider);
  }

  Future<void> retryPending() async {
    final driverId = _driverId;
    if (driverId == null || _retrying) return;
    _retrying = true;
    try {
      final pendingEnd = _repository.readPendingEnd(driverId);
      if (pendingEnd != null && !_ending) await _confirmEnd(pendingEnd);
      if (!ref.mounted) return;
      final mark = state.occupancy;
      final shift = state.shift;
      if (mark == null || !mark.pending || shift?.id != mark.shiftId) return;
      if (mark.isStale(_now())) {
        _dropPendingOccupancy(mark);
        state = state.copyWith(occupancy: _occupancyFor(shift!, null));
        return;
      }
      await _sendOccupancy(mark);
    } finally {
      _retrying = false;
    }
  }

  void _afterBuild() {
    if (!ref.mounted || _driverId == null) return;
    final current = ref.read(assignmentProvider);
    if (current is AsyncData<DriverAssignmentResponse> && !current.isLoading) {
      _onAssignment(null, current);
    }
    unawaited(retryPending());
  }

  StartOutcome _openExistingShift() {
    _resumeTrackingOnNextCheck = true;
    ref.invalidate(assignmentProvider);
    return const StartFailed(ShiftNotices.alreadyInShift);
  }

  Future<DriverShiftResponse> _switchOrReload(
    String shiftId,
    Direction next,
  ) async {
    try {
      return await _repository.switchDirection(shiftId, next);
    } on ApiProblem catch (problem) {
      if (!problem.hasType(ShiftProblemTypes.conflict)) rethrow;
      final reloaded = await _repository.shift(shiftId);
      if (reloaded.status != ShiftStatus.active ||
          reloaded.currentTrip?.direction == next) {
        return reloaded;
      }
      return _repository.switchDirection(shiftId, next);
    }
  }

  Future<bool> _confirmEnd(String shiftId) async {
    try {
      await _repository.end(shiftId);
    } on SessionEndedException {
      return false;
    } on ApiProblem catch (problem) {
      final retryLater =
          problem.isNetworkError ||
          (problem.status ?? 0) >= 500 ||
          problem.status == 401 ||
          problem.status == 429;
      if (retryLater) return false;
    }
    _repository.clearPendingEnd(shiftId);
    return true;
  }

  Future<void> _sendOccupancy(OccupancyMark mark) async {
    try {
      await _repository.reportOccupancy(mark.shiftId, levelOf(mark.level));
    } on SessionEndedException {
      return;
    } on ApiProblem catch (problem) {
      if (!ref.mounted) return;
      if (problem.hasType(ShiftProblemTypes.shiftClosed)) {
        if (state.shift?.id == mark.shiftId) closedByServer();
        return;
      }
      if (!_isRejected(problem)) return;
      _dropPendingOccupancy(mark);
      final shift = state.shift;
      if (shift != null && identical(state.occupancy, mark)) {
        state = state.copyWith(occupancy: _occupancyFor(shift, null));
      }
      return;
    }
    if (!ref.mounted) return;
    _dropPendingOccupancy(mark);
    if (identical(state.occupancy, mark)) {
      state = state.copyWith(occupancy: mark.sent());
    }
  }

  bool _isRejected(ApiProblem problem) {
    final status = problem.status;
    if (status == null || status < 400 || status >= 500) return false;
    return status != 401 && status != 408 && status != 429;
  }

  void _dropPendingOccupancy(OccupancyMark mark) {
    final stored = _repository.readPendingOccupancy();
    if (stored != null &&
        stored.shiftId == mark.shiftId &&
        stored.at.isAtSameMomentAs(mark.at)) {
      _repository.clearPendingOccupancy();
    }
  }

  void _onAssignment(
    AsyncValue<DriverAssignmentResponse>? previous,
    AsyncValue<DriverAssignmentResponse> next,
  ) {
    if (!ref.mounted) return;
    switch (next) {
      case AsyncData(:final value) when !next.isLoading:
        _reconcile(value);
      case AsyncValue(:final ApiProblem error) when error.isNetworkError:
        _resumeOffline();
      default:
        break;
    }
  }

  void _reconcile(DriverAssignmentResponse assignment) {
    final driverId = _driverId;
    if (driverId == null || _ending) return;
    final resume = _resumeTrackingOnNextCheck;
    _resumeTrackingOnNextCheck = false;
    var active = assignment.activeShift;
    if (active != null && active.id == _repository.readPendingEnd(driverId)) {
      active = null;
      unawaited(retryPending());
    }
    if (active == null) {
      if (state.shift != null) closedByServer(refetch: false);
      return;
    }
    _repository.saveSnapshot(driverId, active);
    state = state.copyWith(
      shift: active,
      occupancy: _occupancyFor(active, state.occupancy),
      notice: null,
    );
    if (resume) {
      unawaited(ref.read(trackingControllerProvider.notifier).ensureRunning());
    }
  }

  void _resumeOffline() {
    if (!_resumeTrackingOnNextCheck || state.shift == null || _ending) return;
    _resumeTrackingOnNextCheck = false;
    unawaited(ref.read(trackingControllerProvider.notifier).ensureRunning());
  }

  OccupancyMark? _occupancyFor(
    DriverShiftResponse shift,
    OccupancyMark? current,
  ) {
    final now = _now();
    final stored = _repository.readPendingOccupancy();
    var pending = stored == null || stored.shiftId != shift.id
        ? null
        : OccupancyMark(
            shiftId: shift.id,
            level: occupancyOf(stored.level),
            at: stored.at,
            pending: true,
          );
    if (pending != null && pending.isStale(now)) {
      _dropPendingOccupancy(pending);
      pending = null;
    }
    final candidates = <OccupancyMark>[
      if (current != null &&
          current.shiftId == shift.id &&
          !(current.pending && current.isStale(now)))
        current,
      ?pending,
      if (shift.occupancy case final server?)
        OccupancyMark(
          shiftId: shift.id,
          level: occupancyOf(server.level),
          at: server.reportedAt.toUtc(),
        ),
    ];
    if (candidates.isEmpty) return null;
    var newest = candidates.first;
    for (final candidate in candidates.skip(1)) {
      if (candidate.at.isAfter(newest.at)) newest = candidate;
    }
    return newest;
  }
}
