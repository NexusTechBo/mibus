import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';
import 'package:mibus_pasajero/src/api/interceptors.dart';
import 'package:mibus_pasajero/src/api/line_detail_cache.dart';
import 'package:mibus_pasajero/src/api/public_api.dart';
import 'package:mibus_pasajero/src/location/geo.dart';
import 'package:mibus_pasajero/src/storage/local_store.dart';

import '../fakes.dart';
import 'fake_http_adapter.dart';

Map<String, Object?> detailJson({String name = 'Cala Cala – La Cancha'}) => {
  'id': line105,
  'code': '105',
  'name': name,
  'color': '#0E6B55',
  'centralName': 'Central Cochabamba',
  'routes': <Object?>[],
  'fares': {'current': null, 'scheduled': null},
};

void main() {
  group('LineDetailEtagInterceptor', () {
    late MemoryLocalStore store;
    late LineDetailCache cache;
    late FakeHttpAdapter adapter;
    late Dio dio;

    setUp(() {
      store = MemoryLocalStore();
      cache = LineDetailCache(store);
      adapter = FakeHttpAdapter((_) => jsonReply(detailJson(), etag: '"v1"'));
      dio = fakeDio(adapter, interceptors: [LineDetailEtagInterceptor(cache)]);
    });

    test('a 200 stores the body and the ETag', () async {
      final response = await dio.get<Object?>('/public/lines/$line105');

      expect(response.statusCode, 200);
      expect(adapter.last.headers.containsKey('If-None-Match'), isFalse);
      final cached = await cache.get(line105);
      expect(cached?.etag, '"v1"');
      expect(cached?.body, detailJson());
    });

    test('the next request sends If-None-Match with the stored ETag', () async {
      await dio.get<Object?>('/public/lines/$line105');
      adapter.reply = (_) => notModified(etag: '"v1"');

      await dio.get<Object?>('/public/lines/$line105');

      expect(adapter.last.headers['If-None-Match'], '"v1"');
    });

    test('a 304 returns the stored body as a 200', () async {
      await dio.get<Object?>('/public/lines/$line105');
      adapter.reply = (_) => notModified(etag: '"v1"');

      final response = await dio.get<Object?>('/public/lines/$line105');

      expect(response.statusCode, 200);
      expect(response.data, detailJson());
      expect(response.extra['mibus.fromCache'], isTrue);
    });

    test(
      'a 304 accepted by validateStatus also returns the stored body',
      () async {
        await dio.get<Object?>('/public/lines/$line105');
        adapter.reply = (_) => notModified(etag: '"v1"');

        final response = await dio.get<Object?>(
          '/public/lines/$line105',
          options: Options(validateStatus: (status) => status != null),
        );

        expect(response.statusCode, 200);
        expect(response.data, detailJson());
      },
    );

    test('a 304 without a stored body is left as an error', () async {
      adapter.reply = (_) => notModified();

      await expectLater(
        dio.get<Object?>('/public/lines/$line105'),
        throwsA(
          isA<DioException>().having(
            (e) => e.response?.statusCode,
            'status',
            304,
          ),
        ),
      );
    });

    test('a new 200 replaces the stored body and ETag', () async {
      await dio.get<Object?>('/public/lines/$line105');
      adapter.reply = (_) => jsonReply(detailJson(name: 'Nueva'), etag: '"v2"');

      await dio.get<Object?>('/public/lines/$line105');

      final cached = await cache.get(line105);
      expect(cached?.etag, '"v2"');
      expect(cached?.body['name'], 'Nueva');
    });

    test(
      'without network the error passes and the stored body remains',
      () async {
        await dio.get<Object?>('/public/lines/$line105');
        adapter.reply = offline;

        await expectLater(
          dio.get<Object?>('/public/lines/$line105'),
          throwsA(
            isA<DioException>().having(
              (e) => e.type,
              'type',
              DioExceptionType.connectionError,
            ),
          ),
        );
        expect((await cache.get(line105))?.body, detailJson());
      },
    );

    test('only touches GET /public/lines/{id}', () async {
      adapter.reply = (_) => jsonReply({'ok': true}, etag: '"x"');

      await dio.get<Object?>('/public/lines/$line105/eta');
      await dio.get<Object?>('/public/lines', queryParameters: {'q': 'can'});
      await dio.post<Object?>('/public/lines/$line105');
      await dio.get<Object?>('/public/lines/$line105/eta');

      expect(store.values, isEmpty);
      expect(
        adapter.requests.every((r) => !r.headers.containsKey('If-None-Match')),
        isTrue,
      );
    });

    test('recognizes the line path also under a base URL with a prefix', () {
      final options = RequestOptions(
        baseUrl: 'https://api.mibus.test/v1',
        path: '/public/lines/$line105',
      );

      expect(LineDetailEtagInterceptor.lineIdOf(options), line105);
      expect(
        LineDetailEtagInterceptor.lineIdOf(
          RequestOptions(path: '/public/lines/$line105', method: 'POST'),
        ),
        isNull,
      );
    });

    group('through ApiPublicRepository', () {
      late Directory root;
      late ApiPublicRepository repository;

      setUp(() async {
        root = await Directory.systemTemp.createTemp('mibus_etag_');
        cache = LineDetailCache(FileLocalStore(() async => root));
        dio = fakeDio(
          adapter,
          interceptors: [LineDetailEtagInterceptor(cache)],
        );
        repository = ApiPublicRepository(api.MiBusApi(dio));
      });

      tearDown(() async {
        dio.close();
        await deleteTempDirectory(root);
      });

      test('a 304 is parsed from the body saved on disk', () async {
        final first = await repository.lineDetail(line105);
        adapter.reply = (_) => notModified(etag: '"v1"');

        final second = await repository.lineDetail(line105);

        expect(adapter.last.headers['If-None-Match'], '"v1"');
        expect(second.code, first.code);
        expect(second.name, 'Cala Cala – La Cancha');
      });

      test(
        'without network throws a network ApiProblem and keeps the cache',
        () async {
          await repository.lineDetail(line105);
          adapter.reply = offline;

          await expectLater(
            repository.lineDetail(line105),
            throwsA(
              isA<ApiProblem>().having((p) => p.isNetworkError, 'net', true),
            ),
          );
          final restarted = LineDetailCache(FileLocalStore(() async => root));
          final cached = await restarted.get(line105);
          expect(
            api.PublicLineDetailResponse.fromJson(cached!.body).code,
            '105',
          );
        },
      );
    });
  });

  group('ServerClockInterceptor', () {
    final sentAt = DateTime.utc(2026, 12, 10, 14);
    late List<DateTime> deviceTimes;
    late ServerClock clock;
    late FakeHttpAdapter adapter;
    late Dio dio;

    setUp(() {
      deviceTimes = [sentAt, sentAt.add(const Duration(milliseconds: 200))];
      var index = 0;
      clock = ServerClock(
        deviceNow: () => sentAt,
        monotonicNow: () => Duration.zero,
      );
      adapter = FakeHttpAdapter(
        (_) => jsonReply({'ok': true}, date: DateTime.utc(2026, 12, 10, 15)),
      );
      dio = fakeDio(
        adapter,
        interceptors: [
          ServerClockInterceptor(
            clock,
            now: () => deviceTimes[index++ % deviceTimes.length],
          ),
        ],
      );
    });

    test('samples the offset from the Date header', () async {
      await dio.get<Object?>('/public/arrivals');

      expect(clock.isSynced, isTrue);
      expect(clock.roundTrip, const Duration(milliseconds: 200));
      expect(clock.offset, const Duration(hours: 1, milliseconds: 400));
    });

    test('samples also from error responses', () async {
      adapter.reply = (_) => jsonReply(
        {'type': 'live-unavailable'},
        status: 503,
        date: DateTime.utc(2026, 12, 10, 13, 59, 50),
      );

      await expectLater(
        dio.get<Object?>('/public/lines/$line105/eta'),
        throwsA(isA<DioException>()),
      );

      expect(clock.isSynced, isTrue);
      expect(clock.offset, const Duration(seconds: -9, milliseconds: -600));
    });

    test(
      'does not sample without a Date header or without a response',
      () async {
        adapter.reply = (_) => jsonReply({'ok': true});
        await dio.get<Object?>('/public/arrivals');
        expect(clock.isSynced, isFalse);

        adapter.reply = offline;
        await expectLater(
          dio.get<Object?>('/public/arrivals'),
          throwsA(isA<DioException>()),
        );
        expect(clock.isSynced, isFalse);
      },
    );
  });

  group('ApiPublicRepository coordinates', () {
    late FakeHttpAdapter adapter;
    late ApiPublicRepository repository;

    setUp(() {
      adapter = FakeHttpAdapter((options) {
        if (options.path.endsWith('/eta')) {
          return jsonReply(etaFixture().toJson());
        }
        if (options.path.endsWith('/arrivals')) {
          return jsonReply(arrivalsFixture().toJson());
        }
        return jsonReply(<Object?>[]);
      });
      repository = ApiPublicRepository(api.MiBusApi(fakeDio(adapter)));
    });

    const GeoPoint precise = (lat: -17.3920493, lng: -66.1560517);

    test('rounds /public/arrivals to 4 decimals', () async {
      await repository.arrivals(precise);

      expect(adapter.last.uri.path, '/public/arrivals');
      expect(adapter.last.queryParameters['lat'], -17.392);
      expect(adapter.last.queryParameters['lng'], -66.1561);
    });

    test('rounds /public/lines/{id}/eta to 4 decimals', () async {
      await repository.lineEta(line105, Direction.inbound, precise);

      expect(adapter.last.uri.path, '/public/lines/$line105/eta');
      expect(
        adapter.last.queryParameters['dir'].toString(),
        contains('Inbound'),
      );
      expect(adapter.last.queryParameters['lat'], -17.392);
      expect(adapter.last.queryParameters['lng'], -66.1561);
    });

    test(
      'rounds /public/lines to 3 decimals and omits them without a point',
      () async {
        await repository.searchLines('can', near: precise);
        expect(adapter.last.queryParameters['q'], 'can');
        expect(adapter.last.queryParameters['lat'], -17.392);
        expect(adapter.last.queryParameters['lng'], -66.156);

        await repository.searchLines('can');
        expect(adapter.last.queryParameters.containsKey('lat'), isFalse);
        expect(adapter.last.queryParameters.containsKey('lng'), isFalse);
      },
    );

    test('translates errors into ApiProblem', () async {
      adapter.reply = (_) =>
          jsonReply({'type': 'live-unavailable', 'status': 503}, status: 503);

      await expectLater(
        repository.lineEta(line105, Direction.outbound, precise),
        throwsA(
          isA<ApiProblem>()
              .having((p) => p.status, 'status', 503)
              .having(isLiveUnavailable, 'isLiveUnavailable', true),
        ),
      );

      adapter.reply = offline;
      await expectLater(
        repository.arrivals(precise),
        throwsA(isA<ApiProblem>().having(isOffline, 'isOffline', true)),
      );
    });
  });
}
