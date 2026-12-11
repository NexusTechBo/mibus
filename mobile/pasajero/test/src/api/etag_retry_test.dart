import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/api/interceptors.dart';
import 'package:mibus_pasajero/src/api/line_detail_cache.dart';

import '../fakes.dart';
import 'fake_http_adapter.dart';

void main() {
  test('a 304 without a stored body retries without If-None-Match', () async {
    final cache = LineDetailCache(MemoryLocalStore());
    final adapter = FakeHttpAdapter(
      (options) => options.headers.containsKey('If-None-Match')
          ? notModified()
          : jsonReply({'id': line105}, etag: '"v2"'),
    );
    final dio = Dio(BaseOptions(baseUrl: 'https://api.mibus.test'))
      ..httpClientAdapter = adapter;
    dio.interceptors.add(LineDetailEtagInterceptor(cache, retryWith: dio));
    dio.interceptors.insert(
      0,
      InterceptorsWrapper(
        onRequest: (options, handler) {
          if (options.extra[LineDetailEtagInterceptor.unconditionalKey] !=
              true) {
            options.headers['If-None-Match'] = '"v1"';
          }
          handler.next(options);
        },
      ),
    );

    final response = await dio.get<Object?>('/public/lines/$line105');

    expect(response.statusCode, 200);
    expect(response.data, {'id': line105});
    expect(adapter.requests, hasLength(2));
    expect(adapter.last.headers.containsKey('If-None-Match'), isFalse);
    expect((await cache.get(line105))?.etag, '"v2"');
  });
}
