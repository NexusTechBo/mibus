import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart' as api;

import '../api/public_api.dart';

enum LineSearchStatus { idle, searching, results, error }

final class LineSearchState {
  const LineSearchState({
    this.query = '',
    this.status = LineSearchStatus.idle,
    this.results = const [],
    this.offline = false,
  });

  final String query;

  final LineSearchStatus status;

  final List<api.PublicLineSummaryResponse> results;

  final bool offline;

  bool get active => query.trim().isNotEmpty;
}

enum LineSearchScope { home, lines, fares }

final scopedLineSearchProvider = NotifierProvider.autoDispose
    .family<LineSearchController, LineSearchState, LineSearchScope>(
      (_) => LineSearchController(),
    );

final lineSearchProvider = scopedLineSearchProvider(LineSearchScope.home);

final class LineSearchController extends Notifier<LineSearchState> {
  static const Duration debounce = Duration(milliseconds: 300);

  static const int minLength = 2;

  Timer? _timer;
  int _generation = 0;

  @override
  LineSearchState build() {
    ref.onDispose(() => _timer?.cancel());
    return const LineSearchState();
  }

  void setQuery(String query) {
    _timer?.cancel();
    final generation = ++_generation;
    final trimmed = query.trim();
    if (trimmed.length < minLength) {
      state = LineSearchState(query: query);
      return;
    }
    state = LineSearchState(
      query: query,
      status: LineSearchStatus.searching,
      results: state.results,
    );
    _timer = Timer(debounce, () => unawaited(_search(trimmed, generation)));
  }

  void clear() => setQuery('');

  Future<void> _search(String query, int generation) async {
    try {
      final results = await ref
          .read(publicRepositoryProvider)
          .searchLines(query);
      if (!ref.mounted || generation != _generation) return;
      state = LineSearchState(
        query: state.query,
        status: LineSearchStatus.results,
        results: List.unmodifiable(results),
      );
    } on Exception catch (error) {
      if (!ref.mounted || generation != _generation) return;
      state = LineSearchState(
        query: state.query,
        status: LineSearchStatus.error,
        offline: isOffline(error),
      );
    }
  }
}
