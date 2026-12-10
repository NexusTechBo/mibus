import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../auth/token_refresher.dart';
import '../shift/assignment_provider.dart';
import '../shift/shift_messages.dart';

final todayHistoryProvider =
    FutureProvider.autoDispose<DriverShiftHistoryResponse>(
      (ref) => ref
          .watch(shiftRepositoryProvider)
          .history(ShiftPeriod.today, pageSize: 50),
      retry: retryUnlessSessionEnded,
    );

final weekHistoryProvider =
    FutureProvider.autoDispose<DriverShiftHistoryResponse>(
      (ref) => ref
          .watch(shiftRepositoryProvider)
          .history(ShiftPeriod.week, pageSize: 1),
      retry: retryUnlessSessionEnded,
    );

final class PastShiftsState {
  const PastShiftsState({
    this.items = const [],
    this.total = 0,
    this.page = 0,
    this.loading = false,
    this.error,
  });

  final List<DriverShiftSummaryResponse> items;

  final int total;

  final int page;

  final bool loading;

  final String? error;

  bool get hasMore => items.length < total;

  bool get isEmpty => !loading && error == null && page > 0 && items.isEmpty;
}

final pastShiftsControllerProvider =
    NotifierProvider.autoDispose<PastShiftsController, PastShiftsState>(
      PastShiftsController.new,
    );

final class PastShiftsController extends Notifier<PastShiftsState> {
  static const int pageSize = 20;

  int _request = 0;

  @override
  PastShiftsState build() {
    unawaited(Future.microtask(refresh));
    return const PastShiftsState(loading: true);
  }

  Future<void> refresh() => _load(1);

  Future<void> loadMore() async {
    if (state.loading || state.error != null || !state.hasMore) return;
    await _load(state.page + 1);
  }

  Future<void> retry() => _load(state.items.isEmpty ? 1 : state.page + 1);

  Future<void> _load(int page) async {
    if (!ref.mounted) return;
    final request = ++_request;
    final keep = page > 1 ? state.items : const <DriverShiftSummaryResponse>[];
    final keptPage = page > 1 ? state.page : 0;
    final keptTotal = page > 1 ? state.total : 0;
    state = PastShiftsState(
      items: keep,
      total: keptTotal,
      page: keptPage,
      loading: true,
    );
    try {
      final result = await ref
          .read(shiftRepositoryProvider)
          .history(ShiftPeriod.month, page: page, pageSize: pageSize);
      if (!ref.mounted || request != _request) return;
      state = PastShiftsState(
        items: [...keep, ...result.shifts.items],
        total: result.shifts.total,
        page: result.shifts.page,
      );
    } on SessionEndedException catch (ended) {
      if (!ref.mounted || request != _request) return;
      state = PastShiftsState(
        items: keep,
        total: keptTotal,
        page: keptPage,
        error: ended.reason.message,
      );
    } on ApiProblem catch (problem) {
      if (!ref.mounted || request != _request) return;
      state = PastShiftsState(
        items: keep,
        total: keptTotal,
        page: keptPage,
        error: shiftProblemMessage(problem),
      );
    }
  }
}
