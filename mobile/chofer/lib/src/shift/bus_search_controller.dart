import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../auth/token_refresher.dart';
import 'assignment_provider.dart';
import 'shift_messages.dart';

final class BusSearchState {
  const BusSearchState({
    this.query = '',
    this.items = const [],
    this.total = 0,
    this.page = 0,
    this.loading = false,
    this.error,
  });

  final String query;

  final List<DriverBusOptionResponse> items;

  final int total;

  final int page;

  final bool loading;

  final String? error;

  bool get hasMore => items.length < total;

  bool get isEmpty => !loading && error == null && page > 0 && items.isEmpty;
}

final busSearchControllerProvider =
    NotifierProvider.autoDispose<BusSearchController, BusSearchState>(
      BusSearchController.new,
    );

final class BusSearchController extends Notifier<BusSearchState> {
  int _request = 0;

  @override
  BusSearchState build() {
    unawaited(Future.microtask(() => search('')));
    return const BusSearchState(loading: true);
  }

  Future<void> search(String query) => _load(query: query, page: 1);

  Future<void> loadMore() async {
    if (state.loading || state.error != null || !state.hasMore) return;
    await _load(query: state.query, page: state.page + 1);
  }

  Future<void> retry() =>
      _load(query: state.query, page: state.items.isEmpty ? 1 : state.page + 1);

  Future<void> _load({required String query, required int page}) async {
    if (!ref.mounted) return;
    final request = ++_request;
    final keep = page > 1 ? state.items : const <DriverBusOptionResponse>[];
    state = BusSearchState(
      query: query,
      items: keep,
      total: page > 1 ? state.total : 0,
      page: page > 1 ? state.page : 0,
      loading: true,
    );
    try {
      final result = await ref
          .read(shiftRepositoryProvider)
          .buses(query: query, page: page);
      if (!ref.mounted || request != _request) return;
      state = BusSearchState(
        query: query,
        items: [...keep, ...result.items],
        total: result.total,
        page: result.page,
      );
    } on SessionEndedException catch (ended) {
      if (!ref.mounted || request != _request) return;
      state = BusSearchState(
        query: query,
        items: keep,
        total: state.total,
        page: state.page,
        error: ended.reason.message,
      );
    } on ApiProblem catch (problem) {
      if (!ref.mounted || request != _request) return;
      state = BusSearchState(
        query: query,
        items: keep,
        total: state.total,
        page: state.page,
        error: shiftProblemMessage(problem),
      );
    }
  }
}
