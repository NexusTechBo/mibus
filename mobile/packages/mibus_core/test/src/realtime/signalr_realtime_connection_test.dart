import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:signalr_netcore/iconnection.dart';
import 'package:signalr_netcore/json_hub_protocol.dart';
import 'package:signalr_netcore/signalr_client.dart';

const _recordSeparator = '\u001e';

final class _FakeTransportConnection extends IConnection {
  Completer<void>? startGate;
  int stopCount = 0;
  bool _handshakeDone = false;

  @override
  Future<void> start({TransferFormat? transferFormat}) async {
    final gate = startGate;
    if (gate != null) await gate.future;
  }

  @override
  Future<void> send(Object? data) async {
    if (_handshakeDone) return;
    _handshakeDone = true;
    Timer.run(() => onreceive?.call('{}$_recordSeparator'));
  }

  @override
  Future<void>? stop({Exception? error}) async {
    stopCount++;
    onclose?.call(error: error);
  }

  void serverInvokes(String target, List<Object?> arguments) {
    final args = arguments.map((a) => a is String ? '"$a"' : '$a').join(',');
    onreceive?.call(
      '{"type":1,"target":"$target","arguments":[$args]}$_recordSeparator',
    );
  }

  void drop() => onclose?.call(error: Exception('conexión perdida'));
}

void main() {
  late List<_FakeTransportConnection> transports;
  late List<HubConnection> hubs;
  late SignalRRealtimeConnection connection;
  late List<Object?> closes;

  void Function(_FakeTransportConnection)? nextTransportSetup;

  setUp(() {
    transports = [];
    hubs = [];
    closes = [];
    nextTransportSetup = null;
    connection = SignalRRealtimeConnection(
      hubUri: Uri.parse('http://10.0.2.2:5080/hubs/tracking'),
      startTimeout: const Duration(milliseconds: 50),
      stopTimeout: const Duration(milliseconds: 50),
      hubFactory: () {
        final transport = _FakeTransportConnection();
        nextTransportSetup?.call(transport);
        nextTransportSetup = null;
        transports.add(transport);
        final hub = HubConnection(transport, null, JsonHubProtocol());
        hubs.add(hub);
        return hub;
      },
    );
    connection.onClose(closes.add);
  });

  group('SignalRRealtimeConnection', () {
    test('builds a new HubConnection on every start', () async {
      await connection.start();
      expect(connection.isConnected, isTrue);

      await connection.stop();
      expect(connection.isConnected, isFalse);

      await connection.start();

      expect(hubs, hasLength(2));
      expect(identical(hubs[0], hubs[1]), isFalse);
      expect(connection.isConnected, isTrue);
    });

    test('reports a stop as a close without error', () async {
      await connection.start();

      await connection.stop();

      expect(closes, [null]);
    });

    test('a start that never completes fails after startTimeout', () async {
      nextTransportSetup = (t) => t.startGate = Completer<void>();

      await expectLater(
        connection.start(),
        throwsA(
          isA<RealtimeException>().having(
            (e) => e.message,
            'message',
            contains('Tiempo de espera agotado'),
          ),
        ),
      );
      expect(connection.isConnected, isFalse);

      await connection.start();
      expect(hubs, hasLength(2));
      expect(connection.isConnected, isTrue);
    });

    test('ignores the late close of a discarded connection', () async {
      await connection.start();
      final old = transports.single;

      await connection.start();
      old.drop();
      await pumpEventQueue();

      expect(closes, isEmpty);
      expect(connection.isConnected, isTrue);
    });

    test('reports a lost connection with its error', () async {
      await connection.start();

      transports.single.drop();
      await pumpEventQueue();

      expect(closes.single, isA<Exception>());
      expect(connection.isConnected, isFalse);
    });

    test('attaches handlers to every new connection, once', () async {
      final received = <List<Object?>>[];
      connection.on('BusMoved', received.add);

      await connection.start();
      await connection.stop();
      await connection.start();

      transports.first.serverInvokes('BusMoved', ['viejo']);
      transports.last.serverInvokes('BusMoved', ['nuevo']);
      await pumpEventQueue();

      expect(received, [
        ['nuevo'],
      ]);
    });

    test('invoke without a connection fails with RealtimeException', () {
      expect(connection.invoke('JoinLine'), throwsA(isA<RealtimeException>()));
    });

    test('stop without a connection does nothing', () async {
      await connection.stop();

      expect(hubs, isEmpty);
      expect(closes, isEmpty);
    });
  });
  group('SignalRRealtimeConnection.accessTokenProvider', () {
    HubConnection fakeHub() =>
        HubConnection(_FakeTransportConnection(), null, JsonHubProtocol());

    test('asks for a fresh token on every start', () async {
      var calls = 0;
      final withProvider = SignalRRealtimeConnection(
        hubUri: Uri.parse('http://10.0.2.2:5080/hubs/tracking'),
        accessTokenProvider: () async => 'token-${++calls}',
        startTimeout: const Duration(milliseconds: 50),
        stopTimeout: const Duration(milliseconds: 50),
        hubFactory: fakeHub,
      );

      await withProvider.start();
      await withProvider.stop();
      await withProvider.start();

      expect(calls, 2);
      expect(withProvider.isConnected, isTrue);
      await withProvider.stop();
    });

    test(
      'fails the start without connecting when the token cannot be obtained',
      () async {
        var built = 0;
        final withProvider = SignalRRealtimeConnection(
          hubUri: Uri.parse('http://10.0.2.2:5080/hubs/tracking'),
          accessTokenProvider: () async => throw Exception('sin sesión'),
          hubFactory: () {
            built++;
            return fakeHub();
          },
        );

        await expectLater(
          withProvider.start(),
          throwsA(
            isA<RealtimeException>().having(
              (e) => e.message,
              'message',
              'No se pudo obtener el token de acceso',
            ),
          ),
        );
        expect(built, 0);
        expect(withProvider.isConnected, isFalse);
      },
    );

    test('trackingHub accepts the provider', () {
      final hub = SignalRRealtimeConnection.trackingHub(
        Uri.parse('https://api.mibus.bo'),
        accessTokenProvider: () async => 'jwt',
      );

      expect(hub.isConnected, isFalse);
    });
  });

  group('SignalRRealtimeConnection timeouts', () {
    late List<HubConnection> built;

    setUp(() => built = []);

    HubConnection buildHub() {
      final hub = HubConnection(
        _FakeTransportConnection(),
        null,
        JsonHubProtocol(),
      );
      built.add(hub);
      return hub;
    }

    test('keeps the SignalR defaults of 30 s and 15 s', () async {
      final defaults = SignalRRealtimeConnection(
        hubUri: Uri.parse('http://10.0.2.2:5080/hubs/tracking'),
        hubFactory: buildHub,
      );

      await defaults.start();

      expect(defaults.serverTimeout, const Duration(seconds: 30));
      expect(defaults.keepAliveInterval, const Duration(seconds: 15));
      expect(built.single.serverTimeoutInMilliseconds, 30000);
      expect(built.single.keepAliveIntervalInMilliseconds, 15000);
      await defaults.stop();
    });

    test('applies custom timeouts to every hub it builds', () async {
      final custom = SignalRRealtimeConnection(
        hubUri: Uri.parse('http://10.0.2.2:5080/hubs/tracking'),
        serverTimeout: const Duration(seconds: 20),
        keepAliveInterval: const Duration(seconds: 15),
        hubFactory: buildHub,
      );

      await custom.start();
      await custom.stop();
      await custom.start();

      expect(built, hasLength(2));
      for (final hub in built) {
        expect(hub.serverTimeoutInMilliseconds, 20000);
        expect(hub.keepAliveIntervalInMilliseconds, 15000);
      }
      await custom.stop();
    });

    test('trackingHub passes the timeouts through', () {
      final hub = SignalRRealtimeConnection.trackingHub(
        Uri.parse('https://api.mibus.bo'),
        serverTimeout: const Duration(seconds: 20),
        keepAliveInterval: const Duration(seconds: 10),
      );

      expect(hub.serverTimeout, const Duration(seconds: 20));
      expect(hub.keepAliveInterval, const Duration(seconds: 10));
    });
  });
}
