import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';
import 'package:signalr_netcore/iconnection.dart';
import 'package:signalr_netcore/json_hub_protocol.dart';
import 'package:signalr_netcore/signalr_client.dart';

const _recordSeparator = '\u001e';

/// The transport under a real `HubConnection`, driven by the test.
///
/// Answers the SignalR handshake so `start()` completes, unless
/// [startGate] holds it.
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
    // Empty handshake response = success. Answer on a later event-loop
    // turn, as a network would: HubConnection starts waiting for it only
    // after send() returns.
    Timer.run(() => onreceive?.call('{}$_recordSeparator'));
  }

  @override
  Future<void>? stop({Exception? error}) async {
    stopCount++;
    onclose?.call(error: error);
  }

  /// Simulates the server calling the client method [target].
  void serverInvokes(String target, List<Object?> arguments) {
    final args = arguments.map((a) => a is String ? '"$a"' : '$a').join(',');
    onreceive?.call(
      '{"type":1,"target":"$target","arguments":[$args]}$_recordSeparator',
    );
  }

  /// Simulates the server closing the transport.
  void drop() => onclose?.call(error: Exception('conexión perdida'));
}

void main() {
  late List<_FakeTransportConnection> transports;
  late List<HubConnection> hubs;
  late SignalRRealtimeConnection connection;
  late List<Object?> closes;

  /// Configures the transport of the next `HubConnection` built.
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

      // The next attempt uses a fresh connection and succeeds.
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
}
