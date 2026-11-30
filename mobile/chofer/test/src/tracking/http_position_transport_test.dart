import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:mibus_chofer/src/tracking/backoff_policy.dart';
import 'package:mibus_chofer/src/tracking/http_position_transport.dart';
import 'package:mibus_chofer/src/tracking/position_queue.dart';
import 'package:mibus_chofer/src/tracking/position_sender.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_core/mibus_core.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';
const _token = 'poc-bus-1';

final _batch = PositionBatch(
  sessionId: _sessionId,
  positions: [
    Position(
      seq: 1841,
      lat: -17.3935,
      lng: -66.157,
      accuracyM: 8.5,
      speedKmh: 23.4,
      heading: 270,
      recordedAt: DateTime.utc(2026, 12, 3, 14, 5, 5),
    ),
    Position(
      seq: 1842,
      lat: -17.3936,
      lng: -66.1571,
      accuracyM: 9,
      recordedAt: DateTime.utc(2026, 12, 3, 14, 5, 10, 123),
    ),
  ],
);

http.Response _json(Object body, int status) => http.Response.bytes(
  utf8.encode(jsonEncode(body)),
  status,
  headers: {'content-type': 'application/problem+json; charset=utf-8'},
);

void main() {
  late List<http.Request> requests;

  late int clientsCreated;

  HttpPositionTransport transportReplying(
    FutureOr<http.Response> Function(http.Request request) reply, {
    String baseUrl = 'http://10.0.2.2:5080',
  }) {
    http.Client createClient() {
      clientsCreated++;
      return MockClient((request) async {
        requests.add(request);
        return reply(request);
      });
    }

    return HttpPositionTransport(
      baseUri: Uri.parse(baseUrl),
      deviceToken: _token,
      client: createClient(),
      clientFactory: createClient,
    );
  }

  setUp(() {
    requests = [];
    clientsCreated = 0;
  });

  group('HttpPositionTransport request', () {
    late HttpPositionTransport transport;

    setUp(() {
      transport = transportReplying(
        (_) => _json({
          'accepted': 2,
          'duplicates': 0,
          'rejected': 0,
          'lastSeq': 1842,
        }, 200),
      );
    });

    test('is named HTTP', () {
      expect(transport.name, 'HTTP');
    });

    test('posts to /driver/positions', () async {
      await transport.send(_batch);

      final request = requests.single;
      expect(request.method, 'POST');
      expect(request.url, Uri.parse('http://10.0.2.2:5080/driver/positions'));
    });

    test('keeps the path prefix of the base URL', () async {
      transport = transportReplying(
        (_) => _json({
          'accepted': 2,
          'duplicates': 0,
          'rejected': 0,
          'lastSeq': 1842,
        }, 200),
        baseUrl: 'https://api.mibus.bo/api/',
      );

      await transport.send(_batch);

      expect(
        requests.single.url,
        Uri.parse('https://api.mibus.bo/api/driver/positions'),
      );
    });

    test('authenticates with the device token as Bearer', () async {
      await transport.send(_batch);

      expect(requests.single.headers['Authorization'], 'Bearer poc-bus-1');
    });

    test('sends and accepts JSON', () async {
      await transport.send(_batch);

      final headers = requests.single.headers;
      expect(headers['Content-Type'], startsWith('application/json'));
      expect(headers['Content-Type'], contains('charset=utf-8'));
      expect(headers['Accept'], 'application/json');
    });

    test('sends the batch as the JSON contract', () async {
      await transport.send(_batch);

      final body = jsonDecode(requests.single.body) as Map<String, Object?>;
      expect(body, {
        'sessionId': _sessionId,
        'positions': [
          {
            'seq': 1841,
            'lat': -17.3935,
            'lng': -66.157,
            'accuracyM': 8.5,
            'speedKmh': 23.4,
            'heading': 270,
            'recordedAt': '2026-12-03T14:05:05.000Z',
          },
          {
            'seq': 1842,
            'lat': -17.3936,
            'lng': -66.1571,
            'accuracyM': 9,
            'speedKmh': null,
            'heading': null,
            'recordedAt': '2026-12-03T14:05:10.123Z',
          },
        ],
      });
    });

    test('reuses the same client for every batch', () async {
      await transport.send(_batch);
      await transport.send(_batch);

      expect(requests, hasLength(2));
    });
  });

  group('HttpPositionTransport response', () {
    test('returns the confirmation of a 200', () async {
      final transport = transportReplying(
        (_) => _json({
          'accepted': 11,
          'duplicates': 1,
          'rejected': 0,
          'lastSeq': 1842,
        }, 200),
      );

      expect(
        await transport.send(_batch),
        const PositionBatchResult(
          accepted: 11,
          duplicates: 1,
          rejected: 0,
          lastSeq: 1842,
        ),
      );
    });

    test('maps a 200 with an invalid body to a retryable error', () async {
      for (final body in ['no es json', '[1, 2]', '{"accepted": 1}']) {
        final transport = transportReplying((_) => http.Response(body, 200));

        await expectLater(
          transport.send(_batch),
          throwsA(
            isA<TransportException>()
                .having((e) => e.statusCode, 'statusCode', 200)
                .having((e) => e.rejected, 'rejected', isFalse)
                .having(
                  (e) => e.message,
                  'message',
                  'Respuesta inválida del servidor',
                ),
          ),
          reason: body,
        );
      }
    });

    test('maps a 400 to a rejected batch with the problem title', () async {
      final transport = transportReplying(
        (_) => _json({
          'title': 'Lote inválido',
          'detail': 'El seq debe ser creciente',
          'status': 400,
        }, 400),
      );

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.statusCode, 'statusCode', 400)
              .having((e) => e.rejected, 'rejected', isTrue)
              .having(
                (e) => e.message,
                'message',
                '400: lote inválido '
                    '(Lote inválido (El seq debe ser creciente))',
              ),
        ),
      );
    });

    test('maps a 400 without ProblemDetails to a rejected batch', () async {
      final transport = transportReplying((_) => http.Response('', 400));

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.rejected, 'rejected', isTrue)
              .having(
                (e) => e.message,
                'message',
                '400: lote inválido (sin detalle)',
              ),
        ),
      );
    });

    test('maps a 401 to a retryable error', () async {
      final transport = transportReplying((_) => http.Response('', 401));

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.statusCode, 'statusCode', 401)
              .having((e) => e.rejected, 'rejected', isFalse)
              .having(
                (e) => e.message,
                'message',
                '401: token del dispositivo no válido',
              ),
        ),
      );
    });

    test('maps a 500 to a retryable error', () async {
      final transport = transportReplying((_) => http.Response('boom', 500));

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.statusCode, 'statusCode', 500)
              .having((e) => e.rejected, 'rejected', isFalse)
              .having((e) => e.message, 'message', '500: error del servidor'),
        ),
      );
    });

    test('shows the problem title of a 5xx', () async {
      final transport = transportReplying(
        (_) => _json({'title': 'Servicio no disponible'}, 503),
      );

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.statusCode, 'statusCode', 503)
              .having((e) => e.rejected, 'rejected', isFalse)
              .having(
                (e) => e.message,
                'message',
                '503: Servicio no disponible',
              ),
        ),
      );
    });

    test('maps a 409 (reserved for Hito 4) to a retryable error', () async {
      final transport = transportReplying(
        (_) => _json({'title': 'no-active-shift'}, 409),
      );

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.statusCode, 'statusCode', 409)
              .having((e) => e.rejected, 'rejected', isFalse),
        ),
      );
    });

    test('maps a network error to a retryable error without status', () async {
      final transport = transportReplying(
        (request) =>
            throw http.ClientException('Connection refused', request.url),
      );

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.statusCode, 'statusCode', isNull)
              .having((e) => e.rejected, 'rejected', isFalse)
              .having((e) => e.cause, 'cause', isA<http.ClientException>())
              .having(
                (e) => e.message,
                'message',
                'Sin conexión: Connection refused',
              ),
        ),
      );
    });
  });

  group('HttpPositionTransport with PositionSender', () {
    const fastBackoff = BackoffPolicy(
      minDelay: Duration(milliseconds: 20),
      maxDelay: Duration(milliseconds: 20),
      jitter: 0,
    );

    late PositionQueue queue;
    late List<Object> failures;
    late List<List<Position>> rejected;

    PositionSender senderOver(HttpPositionTransport transport) =>
        PositionSender(
          queue: queue,
          transport: transport,
          backoff: fastBackoff,
          timeout: const Duration(milliseconds: 30),
          onFailure: (error, _) => failures.add(error),
          onRejected: (discarded, _, _) => rejected.add(discarded),
        );

    setUp(() {
      queue = PositionQueue(sessionId: _sessionId)
        ..add(
          lat: -17.39,
          lng: -66.15,
          accuracyM: 8,
          recordedAt: DateTime.utc(2026),
        );
      failures = [];
      rejected = [];
    });

    test('a request without answer times out and is retried', () async {
      var calls = 0;
      final retried = Completer<void>();
      final sender = senderOver(
        transportReplying((request) {
          calls++;
          if (calls == 1) return Completer<http.Response>().future;
          retried.complete();
          return _json({
            'accepted': 1,
            'duplicates': 0,
            'rejected': 0,
            'lastSeq': 1,
          }, 200);
        }),
      );
      addTearDown(sender.close);

      sender.trigger();
      await retried.future.timeout(const Duration(seconds: 2));
      await pumpEventQueue();

      expect(failures.single, isA<TransportException>());
      expect(
        (failures.single as TransportException).message,
        startsWith('Tiempo de espera agotado'),
      );
      expect(queue.isEmpty, isTrue);
      // The timeout reset the transport: the retry went on a new client.
      expect(clientsCreated, 2);
    });

    test('a 400 discards the batch without retrying', () async {
      final sender = senderOver(
        transportReplying((_) => _json({'title': 'Lote vacío'}, 400)),
      );
      addTearDown(sender.close);

      sender.trigger();
      await pumpEventQueue();

      expect(requests, hasLength(1));
      expect(rejected.single.single.seq, 1);
      expect(failures, isEmpty);
      expect(sender.isWaitingToRetry, isFalse);
      expect(queue.isEmpty, isTrue);
    });

    test('a 401 keeps the batch and retries', () async {
      final sender = senderOver(
        transportReplying((_) => http.Response('', 401)),
      );
      addTearDown(sender.close);

      sender.trigger();
      await pumpEventQueue();

      expect(failures.single, isA<TransportException>());
      expect(sender.isWaitingToRetry, isTrue);
      expect(queue.length, 1);
    });
  });
}
