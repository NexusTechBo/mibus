import 'dart:async';

import 'package:mibus_core/mibus_core.dart';

/// A hand-written [RealtimeConnection] that the test drives.
///
/// - [startErrors] holds the outcome of the next `start()` calls, in order:
///   `null` succeeds, anything else is thrown. When it is empty, `start()`
///   succeeds.
/// - Set [startGate] to hold `start()` until the test completes it.
/// - [onInvoke] answers hub calls; every call is kept in [invocations].
/// - [drop] simulates a lost connection; [emit] a server-to-client message.
final class FakeRealtimeConnection implements RealtimeConnection {
  final List<Object?> startErrors = [];
  Completer<void>? startGate;
  int startCount = 0;
  int stopCount = 0;
  final List<(String, List<Object>)> invocations = [];
  Future<Object?> Function(String method, List<Object> args) onInvoke = (
    _,
    _,
  ) async => null;

  final Map<String, void Function(List<Object?> args)> _handlers = {};
  final List<void Function(Object? error)> _closeCallbacks = [];
  bool _connected = false;

  /// The arguments of every call to the hub [method].
  List<List<Object>> callsTo(String method) => [
    for (final (name, args) in invocations)
      if (name == method) args,
  ];

  @override
  bool get isConnected => _connected;

  @override
  Future<void> start() async {
    startCount++;
    final gate = startGate;
    if (gate != null) await gate.future;
    if (startErrors.isNotEmpty) {
      final error = startErrors.removeAt(0);
      if (error != null) throw error;
    }
    _connected = true;
  }

  @override
  Future<void> stop() async {
    stopCount++;
    if (!_connected) return;
    _connected = false;
    _notifyClosed(null);
  }

  @override
  Future<Object?> invoke(String method, [List<Object> args = const []]) {
    invocations.add((method, args));
    if (!_connected) {
      return Future.error(RealtimeException('Falló $method'));
    }
    return onInvoke(method, args);
  }

  @override
  void on(String method, void Function(List<Object?> args) handler) {
    _handlers[method] = handler;
  }

  @override
  void onClose(void Function(Object? error) callback) {
    _closeCallbacks.add(callback);
  }

  /// Simulates the server closing the connection with [error].
  void drop([Object? error = 'conexión perdida']) {
    _connected = false;
    _notifyClosed(error);
  }

  /// Simulates the server sending [method] with [args].
  void emit(String method, List<Object?> args) => _handlers[method]?.call(args);

  void _notifyClosed(Object? error) {
    for (final callback in _closeCallbacks) {
      callback(error);
    }
  }
}
