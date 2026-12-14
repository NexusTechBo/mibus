import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/api/public_api.dart';
import 'package:mibus_pasajero/src/home/line_search_provider.dart';
import 'package:mibus_pasajero/src/location/geo.dart';

import '../fakes.dart';

api.PublicLineSummaryResponse summary(String code) =>
    api.PublicLineSummaryResponse.fromJson({
      'id': line105,
      'code': code,
      'name': 'Línea $code',
      'color': '#0E6B55',
      'centralName': 'Central Cochabamba',
      'directions': <Object?>[],
    });

final class SearchRepository implements PublicRepository {
  final List<(String, GeoPoint?)> searches = [];
  final Map<String, Completer<List<api.PublicLineSummaryResponse>>> pending =
      {};
  Object? error;

  @override
  Future<List<api.PublicLineSummaryResponse>> searchLines(
    String query, {
    GeoPoint? near,
  }) {
    searches.add((query, near));
    if (error case final error?) return Future.error(error);
    return (pending[query] = Completer()).future;
  }

  void answer(String query, List<api.PublicLineSummaryResponse> results) =>
      pending[query]!.complete(results);

  @override
  Future<api.PublicArrivalsResponse> arrivals(GeoPoint origin) =>
      throw UnimplementedError();

  @override
  Future<api.PublicLineDetailResponse> lineDetail(String lineId) =>
      throw UnimplementedError();

  @override
  Future<api.LineEtaResponse> lineEta(
    String lineId,
    Direction direction,
    GeoPoint origin,
  ) => throw UnimplementedError();

  @override
  Future<List<api.PublicLiveBusResponse>> lineBuses(String lineId) =>
      throw UnimplementedError();

  @override
  Future<api.PublicFareQuoteResponse> fareQuote(String lineId, GeoPoint from) =>
      throw UnimplementedError();
}

void main() {
  late SearchRepository repository;
  late ProviderContainer container;

  setUp(() {
    repository = SearchRepository();
    container = ProviderContainer(
      overrides: [publicRepositoryProvider.overrideWithValue(repository)],
    );
    container.listen(lineSearchProvider, (_, _) {});
  });

  tearDown(() => container.dispose());

  LineSearchController controller() =>
      container.read(lineSearchProvider.notifier);

  LineSearchState state() => container.read(lineSearchProvider);

  testWidgets('waits 300 ms after the last keystroke', (tester) async {
    controller().setQuery('ca');
    await tester.pump(const Duration(milliseconds: 200));
    controller().setQuery('can');
    await tester.pump(const Duration(milliseconds: 299));

    expect(repository.searches, isEmpty);
    expect(state().status, LineSearchStatus.searching);

    await tester.pump(const Duration(milliseconds: 1));
    expect(repository.searches, [('can', null)]);

    repository.answer('can', [summary('105')]);
    await tester.pump();
    expect(state().status, LineSearchStatus.results);
    expect(state().results.single.code, '105');
  });

  testWidgets('needs at least 2 letters and searches without coordinates', (
    tester,
  ) async {
    controller().setQuery(' c ');
    await tester.pump(const Duration(seconds: 1));

    expect(repository.searches, isEmpty);
    expect(state().status, LineSearchStatus.idle);
    expect(state().active, isTrue);

    controller().setQuery('  105  ');
    await tester.pump(const Duration(milliseconds: 300));
    expect(repository.searches, [('105', null)]);
    repository.answer('105', const []);
    await tester.pump();
  });

  testWidgets('ignores the answer of an older query', (tester) async {
    controller().setQuery('cala');
    await tester.pump(const Duration(milliseconds: 300));
    controller().setQuery('cancha');
    await tester.pump(const Duration(milliseconds: 300));

    repository.answer('cancha', [summary('105')]);
    await tester.pump();
    repository.answer('cala', [summary('210')]);
    await tester.pump();

    expect(state().query, 'cancha');
    expect(state().results.single.code, '105');
  });

  testWidgets('keeps the last results while a new query is waiting', (
    tester,
  ) async {
    controller().setQuery('can');
    await tester.pump(const Duration(milliseconds: 300));
    repository.answer('can', [summary('105')]);
    await tester.pump();

    controller().setQuery('canc');

    expect(state().status, LineSearchStatus.searching);
    expect(state().results.single.code, '105');
    await tester.pump(const Duration(milliseconds: 300));
    repository.answer('canc', const []);
    await tester.pump();
  });

  testWidgets('clearing cancels the pending search', (tester) async {
    controller().setQuery('can');
    await tester.pump(const Duration(milliseconds: 100));
    controller().clear();
    await tester.pump(const Duration(seconds: 1));

    expect(repository.searches, isEmpty);
    expect(state().active, isFalse);
  });

  testWidgets('reports when it is offline', (tester) async {
    repository.error = const ApiProblem();
    controller().setQuery('can');
    await tester.pump(const Duration(milliseconds: 300));
    await tester.pump();

    expect(state().status, LineSearchStatus.error);
    expect(state().offline, isTrue);

    repository.error = const ApiProblem(status: 500);
    controller().setQuery('cala');
    await tester.pump(const Duration(milliseconds: 300));
    await tester.pump();
    expect(state().status, LineSearchStatus.error);
    expect(state().offline, isFalse);
  });
}
