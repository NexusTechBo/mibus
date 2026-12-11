import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';

typedef FakeReply = ResponseBody Function(RequestOptions options);

final class FakeHttpAdapter implements HttpClientAdapter {
  FakeHttpAdapter(this.reply);

  FakeReply reply;
  final List<RequestOptions> requests = [];

  RequestOptions get last => requests.last;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    requests.add(options);
    return reply(options);
  }

  @override
  void close({bool force = false}) {}
}

ResponseBody jsonReply(
  Object? body, {
  int status = 200,
  String? etag,
  DateTime? date,
}) => ResponseBody.fromString(
  body == null ? '' : jsonEncode(body),
  status,
  headers: {
    Headers.contentTypeHeader: [Headers.jsonContentType],
    'etag': ?(etag == null ? null : [etag]),
    'date': ?(date == null ? null : [HttpDate.format(date)]),
  },
);

ResponseBody notModified({String? etag, DateTime? date}) =>
    ResponseBody.fromString(
      '',
      304,
      headers: {
        'etag': ?(etag == null ? null : [etag]),
        'date': ?(date == null ? null : [HttpDate.format(date)]),
      },
    );

Never offline(RequestOptions options) => throw DioException.connectionError(
  requestOptions: options,
  reason: 'Sin red',
  error: const SocketException('Sin red'),
);

Dio fakeDio(
  FakeHttpAdapter adapter, {
  List<Interceptor> interceptors = const [],
}) => Dio(BaseOptions(baseUrl: 'https://api.mibus.test'))
  ..httpClientAdapter = adapter
  ..interceptors.addAll(interceptors);

Future<void> deleteTempDirectory(Directory directory) async {
  for (var attempt = 0; attempt < 10; attempt++) {
    try {
      if (await directory.exists()) await directory.delete(recursive: true);
      return;
    } on FileSystemException {
      await Future<void>.delayed(const Duration(milliseconds: 50));
    }
  }
}
