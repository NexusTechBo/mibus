import 'dart:async';
import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/tracking/position_transport.dart';
import 'package:mibus_chofer/src/tracking/signalr_position_transport.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:signalr_netcore/iconnection.dart';
import 'package:signalr_netcore/json_hub_protocol.dart';
import 'package:signalr_netcore/signalr_client.dart';

const _sessionId = '3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c';

final _batch = PositionBatch(
  sessionId: _sessionId,
  positions: [
    Position(
      seq: 1842,
      lat: -17.3935,
      lng: -66.157,
      accuracyM: 8.5,
      recordedAt: DateTime.utc(2026, 12, 3, 14, 5, 10, 123),
    ),
  ],
);

final class _FakeConnection implements RealtimeConnection {
  bool connected = false;
  int startCount = 0;
  int stopCount = 0;
  Object? startError;
  final List<(String, List<Object>)> invocations = [];
  Future<Object?> Function() answer = () async => {
    'accepted': 1,
    'duplicates': 0,
    'rejected': 0,
    'lastSeq': 1842,
  };

  @override
  bool get isConnected => connected;

  @override
  Future<void> start() async {
    startCount++;
    if (startError != null) throw startError!;
    connected = true;
  }

  @override
  Future<void> stop() async {
    stopCount++;
    connected = false;
  }

  @override
  Future<Object?> invoke(String method, [List<Object> args = const []]) {
    invocations.add((method, args));
    return answer();
  }

  @override
  void on(String method, void Function(List<Object?> args) handler) {}

  @override
  void onClose(void Function(Object? error) callback) {}
}

void main() {
  late _FakeConnection connection;
  late SignalRPositionTransport transport;

  setUp(() {
    connection = _FakeConnection();
    transport = SignalRPositionTransport(connection: connection);
  });

  group('SignalRPositionTransport', () {
    test('is named SignalR', () {
      expect(transport.name, 'SignalR');
    });

    test('opens the connection lazily and calls SendPositions', () async {
      final result = await transport.send(_batch);

      expect(connection.startCount, 1);
      final (method, args) = connection.invocations.single;
      expect(method, 'SendPositions');
      expect(args.single, _batch.toJson());
      expect(result.lastSeq, 1842);
    });

    test('reuses an open connection', () async {
      await transport.send(_batch);
      await transport.send(_batch);

      expect(connection.startCount, 1);
    });

    test('reopens the connection after it dropped', () async {
      await transport.send(_batch);
      connection.connected = false;

      await transport.send(_batch);

      expect(connection.startCount, 2);
    });

    RealtimeException serverError(String message) =>
        RealtimeException('Falló SendPositions', null, message);

    test('rejects the batch only with the invalid-batch: marker', () async {
      connection.answer = () => Future.error(
        serverError(
          "An unexpected error occurred invoking 'SendPositions' on the "
          'server. HubException: invalid-batch: El lote está vacío',
        ),
      );

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.rejected, 'rejected', isTrue)
              .having((e) => e.message, 'message', contains('Lote inválido')),
        ),
      );
    });

    test('flags a closed shift with the no-active-shift: marker', () async {
      connection.answer = () => Future.error(
        serverError(
          "An unexpected error occurred invoking 'SendPositions' on the "
          'server. HubException: no-active-shift: El chofer no tiene un '
          'turno activo',
        ),
      );

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.noActiveShift, 'noActiveShift', isTrue)
              .having((e) => e.rejected, 'rejected', isFalse)
              .having((e) => e.message, 'message', contains('Sin turno')),
        ),
      );
    });

    for (final (description, message) in [
      (
        'a HubException without the marker',
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server. HubException: El lote está vacío',
      ),
      (
        'an authorization error',
        "Failed to invoke 'SendPositions' because user is unauthorized",
      ),
      (
        'a generic server error',
        "An unexpected error occurred invoking 'SendPositions' on the "
            'server.',
      ),
    ]) {
      test('retries $description', () async {
        connection.answer = () => Future.error(serverError(message));

        await expectLater(
          transport.send(_batch),
          throwsA(
            isA<TransportException>().having(
              (e) => e.rejected,
              'rejected',
              isFalse,
            ),
          ),
        );
      });
    }

    test('maps a failed connection to a retryable error', () async {
      connection.startError = const RealtimeException(
        'No se pudo conectar al hub',
        'socket',
      );

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.rejected, 'rejected', isFalse)
              .having((e) => e.message, 'message', 'No se pudo conectar al hub')
              .having((e) => e.cause, 'cause', 'socket'),
        ),
      );
    });

    test('has no timeout of its own: a slow answer is awaited', () async {
      final answer = Completer<Object?>();
      connection.answer = () => answer.future;

      final send = transport.send(_batch);
      await Future<void>.delayed(const Duration(milliseconds: 50));
      expect(connection.stopCount, 0);

      answer.complete({
        'accepted': 1,
        'duplicates': 0,
        'rejected': 0,
        'lastSeq': 1842,
      });
      expect((await send).lastSeq, 1842);
    });

    test('reset closes the connection so the next send reopens it', () async {
      await transport.send(_batch);

      await transport.reset();
      expect(connection.stopCount, 1);
      expect(connection.isConnected, isFalse);

      await transport.send(_batch);
      expect(connection.startCount, 2);
    });

    test('maps an answer that is not an object to a retryable error', () async {
      connection.answer = () async => [1, 2];

      await expectLater(
        transport.send(_batch),
        throwsA(
          isA<TransportException>()
              .having((e) => e.rejected, 'rejected', isFalse)
              .having(
                (e) => e.message,
                'message',
                'Respuesta inválida del servidor',
              ),
        ),
      );
    });

    test('close swallows errors from the connection', () async {
      final failing = _FailingStopConnection();
      final transport = SignalRPositionTransport(connection: failing);

      await transport.close();

      expect(failing.stopCalled, isTrue);
    });
  });

  group('SignalRPositionTransport over SignalRRealtimeConnection', () {
    test('reset followed by a send opens a new HubConnection', () async {
      final hubs = <HubConnection>[];
      final transport = SignalRPositionTransport(
        connection: SignalRRealtimeConnection(
          hubUri: Uri.parse('http://10.0.2.2:5080/hubs/tracking'),
          hubFactory: () {
            final hub = HubConnection(_HubTransport(), null, JsonHubProtocol());
            hubs.add(hub);
            return hub;
          },
        ),
      );

      expect((await transport.send(_batch)).lastSeq, 1842);
      await transport.reset();
      expect((await transport.send(_batch)).lastSeq, 1842);

      expect(hubs, hasLength(2));
      expect(identical(hubs[0], hubs[1]), isFalse);
      expect(hubs[0].state, HubConnectionState.Disconnected);
      expect(hubs[1].state, HubConnectionState.Connected);
      await transport.close();
    });
  });
}

final class _FailingStopConnection extends _FakeConnection {
  bool stopCalled = false;

  @override
  Future<void> stop() async {
    stopCalled = true;
    throw const RealtimeException('No se pudo cerrar la conexión');
  }
}

const _recordSeparator = '';

final class _HubTransport extends IConnection {
  bool _handshakeDone = false;

  @override
  Future<void> start({TransferFormat? transferFormat}) async {}

  @override
  Future<void> send(Object? data) async {
    final String reply;
    if (!_handshakeDone) {
      _handshakeDone = true;
      reply = '{}';
    } else {
      final message = jsonDecode((data! as String).split(_recordSeparator)[0]);
      if (message is! Map || message['type'] != 1) return;
      reply = jsonEncode({
        'type': 3,
        'invocationId': message['invocationId'],
        'result': {
          'accepted': 1,
          'duplicates': 0,
          'rejected': 0,
          'lastSeq': 1842,
        },
      });
    }
    Timer.run(() => onreceive?.call('$reply$_recordSeparator'));
  }

  @override
  Future<void>? stop({Exception? error}) async {
    onclose?.call(error: error);
  }
}
