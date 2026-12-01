import 'dart:async';

import 'package:flutter/foundation.dart';

import '../permissions/permission_flow.dart';
import '../tracking/tracking_service.dart';
import '../tracking/tracking_stats.dart';

/// The state and actions of the driver's proof of concept screen.
class ChoferPocController extends ChangeNotifier {
  /// Creates the controller; call [init] once the screen is shown.
  ChoferPocController({required this._service, required this._permissions});

  final TrackingService _service;
  final PermissionFlow _permissions;
  StreamSubscription<TrackingStats>? _statsSubscription;

  bool _running = false;
  bool _busy = false;
  TrackingStats? _stats;
  PermissionSummary? _permissionSummary;
  String? _message;

  /// Whether the tracking service is running.
  bool get isRunning => _running;

  /// Whether a start or stop is in progress.
  bool get isBusy => _busy;

  /// The last stats received from the service.
  TrackingStats? get stats => _stats;

  /// The last known permission state.
  PermissionSummary? get permissionSummary => _permissionSummary;

  /// A message for the driver (error or hint), if any.
  String? get message => _message;

  /// Reads the service and permission state.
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

  /// Runs the permission flow and starts the service if allowed.
  ///
  /// [explain] shows the explanation of each permission step.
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

  /// Stops the service.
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

  /// Refreshes the permission state, e.g. when returning from settings.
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
