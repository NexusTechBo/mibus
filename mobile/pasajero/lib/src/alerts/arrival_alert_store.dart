import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/mibus_core.dart';

import '../api/public_api.dart';
import '../app/activity.dart';
import '../storage/local_store.dart';
import 'arrival_alert.dart';
import 'notification_gateway.dart';

const String arrivalAlertKey = 'arrival-alert';

const int arrivalAlertNotificationId = 105;

enum AlertStartResult { started, replaced, permissionDenied, channelDisabled }

final arrivalAlertPolicyProvider = Provider<ArrivalAlertPolicy>(
  (ref) => const ArrivalAlertPolicy(),
);

final arrivalAlertProvider =
    NotifierProvider<ArrivalAlertController, ArrivalAlert?>(
      ArrivalAlertController.new,
    );

final class ArrivalAlertController extends Notifier<ArrivalAlert?> {
  bool _changed = false;

  @override
  ArrivalAlert? build() {
    unawaited(_load());
    return null;
  }

  Future<void> _load() async {
    Object? stored;
    try {
      stored = await ref.read(settingsStoreProvider).read(arrivalAlertKey);
    } on Exception {
      stored = null;
    }
    if (!ref.mounted || _changed) return;
    final alert = ArrivalAlert.tryFromJson(stored);
    if (alert == null) {
      if (stored != null) await _persist(null);
      return;
    }
    final policy = ref.read(arrivalAlertPolicyProvider);
    if (policy.isExpired(alert, ref.read(wallClockProvider)())) {
      if (alert.scheduledAt != null) await _cancelIfPending();
      if (!ref.mounted || _changed) return;
      await _persist(null);
      return;
    }
    if (alert.scheduledAt == null || !ref.read(appVisibleProvider)) {
      state = alert;
      return;
    }
    final settled = await settleScheduled(alert);
    if (!ref.mounted || _changed) return;
    state = settled;
    await _persist(settled);
  }

  Future<ArrivalAlert?> settleScheduled(ArrivalAlert alert) async {
    final gateway = ref.read(notificationGatewayProvider);
    final policy = ref.read(arrivalAlertPolicyProvider);
    bool pending;
    try {
      pending = await gateway.isPending(arrivalAlertNotificationId);
    } on Exception {
      pending = false;
    }
    if (!pending &&
        policy.deliveredWhileAway(alert, ref.read(wallClockProvider)())) {
      return null;
    }
    if (pending) {
      try {
        await gateway.cancel(arrivalAlertNotificationId);
      } on Exception {
        return alert;
      }
    }
    return alert.withScheduledAt(null);
  }

  Future<void> _cancelIfPending() async {
    final gateway = ref.read(notificationGatewayProvider);
    try {
      if (await gateway.isPending(arrivalAlertNotificationId)) {
        await gateway.cancel(arrivalAlertNotificationId);
      }
    } on Exception {
      return;
    }
  }

  Future<AlertStartResult> start({
    required String lineId,
    required Direction direction,
    required String lineCode,
    String? destination,
    Iterable<ArrivalCandidate> current = const [],
  }) async {
    final access = await ref
        .read(notificationGatewayProvider)
        .requestPermission();
    if (!ref.mounted) return AlertStartResult.permissionDenied;
    switch (access) {
      case NotificationAccess.denied:
        return AlertStartResult.permissionDenied;
      case NotificationAccess.channelDisabled:
        return AlertStartResult.channelDisabled;
      case NotificationAccess.granted:
        break;
    }
    final previous = state;
    final alert = ref
        .read(arrivalAlertPolicyProvider)
        .create(
          lineId: lineId,
          direction: direction,
          lineCode: lineCode,
          destination: destination,
          now: ref.read(wallClockProvider)(),
          current: current,
        );
    if (previous?.scheduledAt != null) await _cancelIfPending();
    _set(alert);
    return previous != null && previous.key != alert.key
        ? AlertStartResult.replaced
        : AlertStartResult.started;
  }

  Future<void> cancel() async {
    final previous = state;
    _set(null);
    if (previous?.scheduledAt != null) await _cancelIfPending();
  }

  void finish() => _set(null);

  void replaceIfCurrent(ArrivalAlert expected, ArrivalAlert? next) {
    if (state != expected) return;
    _set(next);
  }

  void markScheduled(DateTime? at) {
    final current = state;
    if (current == null || current.scheduledAt == at) return;
    _set(current.withScheduledAt(at));
  }

  void _set(ArrivalAlert? alert) {
    _changed = true;
    state = alert;
    unawaited(_persist(alert));
  }

  Future<void> _persist(ArrivalAlert? alert) async {
    final store = ref.read(settingsStoreProvider);
    try {
      if (alert == null) {
        await store.delete(arrivalAlertKey);
      } else {
        await store.write(arrivalAlertKey, alert.toJson());
      }
    } on Exception {
      return;
    }
  }
}
