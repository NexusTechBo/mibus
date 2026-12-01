import 'dart:async';

import 'package:flutter/foundation.dart';

import '../permissions/permission_flow.dart';
import '../tracking/tracking_service.dart';
import '../tracking/tracking_stats.dart';

class ChoferPocController extends ChangeNotifier {
  ChoferPocController({required this._service, required this._permissions});

  final TrackingService _service;
  final PermissionFlow _permissions;
  StreamSubscription<TrackingStats>? _statsSubscription;

  bool _running = false;
  bool _busy = false;
  TrackingStats? _stats;
  PermissionSummary? _permissionSummary;
  String? _message;

  bool get isRunning => _running;

  bool get isBusy => _busy;

  TrackingStats? get stats => _stats;

  PermissionSummary? get permissionSummary => _permissionSummary;

  String? get message => _message;

  Future<void> init() async {
    _statsSubscription ??= _service.stats.listen((stats) {
      _stats = stats;
      notifyListeners();
    });
    try {
      _running = await _service.isRunning();
      if (_running) _service.requestStats();
      _permissionSummary = await _permissions.check();
    } on Exception catch (error) {
      _message = 'No se pudo leer el estado: $error';
    }
    notifyListeners();
  }

  Future<void> start(ExplainStep explain) async {
    if (_busy || _running) return;
    _setBusy(true);
    try {
      final summary = await _permissions.run(explain);
      _permissionSummary = summary;
      final reason = summary.blockingReason;
      if (reason != null) {
        _message = reason;
        return;
      }
      await _service.start();
      _running = true;
      _stats = null;
      _message = null;
    } on Exception catch (error) {
      _message = '$error';
    } finally {
      _setBusy(false);
    }
  }

  Future<void> stop() async {
    if (_busy || !_running) return;
    _setBusy(true);
    try {
      await _service.stop();
      _running = false;
      _message = null;
    } on Exception catch (error) {
      _message = '$error';
    } finally {
      _setBusy(false);
    }
  }

  Future<void> refreshPermissions() async {
    try {
      _permissionSummary = await _permissions.check();
      _running = await _service.isRunning();
    } on Exception catch (error) {
      _message = 'No se pudo leer el estado: $error';
    }
    notifyListeners();
  }

  void _setBusy(bool value) {
    _busy = value;
    notifyListeners();
  }

  @override
  void dispose() {
    unawaited(_statsSubscription?.cancel());
    _service.dispose();
    super.dispose();
  }
}
