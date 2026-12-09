import 'dart:async';

import 'package:flutter/foundation.dart';

import '../permissions/permission_flow.dart';
import '../tracking/protocol.dart';
import '../tracking/tracking_bridge.dart';

class ChoferPocController extends ChangeNotifier {
  ChoferPocController({required this._bridge, required this._permissions});

  final TrackingBridge _bridge;
  final PermissionFlow _permissions;
  StreamSubscription<ServiceMessage>? _messages;

  bool _running = false;
  bool _busy = false;
  TrackingStatus? _status;
  StopReason? _lastStop;
  PermissionSummary? _permissionSummary;
  String? _message;

  bool get isRunning => _running;

  bool get isBusy => _busy;

  TrackingStatus? get status => _status;

  StopReason? get lastStop => _lastStop;

  PermissionSummary? get permissionSummary => _permissionSummary;

  String? get message => _message;

  Future<void> init() async {
    _messages ??= _bridge.messages.listen(_onMessage);
    try {
      _running = await _bridge.isRunning();
      if (_running) _bridge.requestStatus();
      _permissionSummary = await _permissions.check();
    } on Exception catch (error) {
      _message = 'No se pudo leer el estado: $error';
    }
    notifyListeners();
  }

  Future<void> start() async {
    if (_busy || _running) return;
    _setBusy(true);
    try {
      final summary = await _permissions.check();
      _permissionSummary = summary;
      final reason = summary.blockingReason;
      if (reason != null) {
        _message = reason;
        return;
      }
      await _bridge.start();
      _running = true;
      _status = null;
      _lastStop = null;
      _message = null;
    } on Exception catch (error) {
      _message = '$error';
    } finally {
      _setBusy(false);
    }
  }

  Future<void> finish() async {
    if (_busy || !_running) return;
    _setBusy(true);
    try {
      final reason = await _bridge.finish();
      _running = false;
      _lastStop = reason ?? _lastStop;
      _message = reason == null
          ? 'El servicio no confirmó a tiempo; se detuvo igual.'
          : null;
    } on Exception catch (error) {
      _message = '$error';
    } finally {
      _setBusy(false);
    }
  }

  Future<void> refresh() async {
    try {
      _permissionSummary = await _permissions.check();
      _running = await _bridge.isRunning();
      if (_running) _bridge.requestStatus();
    } on Exception catch (error) {
      _message = 'No se pudo leer el estado: $error';
    }
    notifyListeners();
  }

  void _onMessage(ServiceMessage message) {
    switch (message) {
      case StatusMessage(:final status):
        _status = status;
      case StoppedMessage(:final reason):
        _lastStop = reason;
        if (reason != StopReason.ended) _running = false;
    }
    notifyListeners();
  }

  void _setBusy(bool value) {
    _busy = value;
    notifyListeners();
  }

  @override
  void dispose() {
    unawaited(_messages?.cancel());
    super.dispose();
  }
}
