import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api/public_api.dart';
import '../app/activity.dart';
import '../lines/next_arrivals_provider.dart';
import 'arrival_alert.dart';
import 'arrival_alert_store.dart';
import 'notification_gateway.dart';

List<ArrivalCandidate> arrivalCandidates(NextArrivals arrivals) =>
    arrivals.status != ArrivalsStatus.ready
    ? const []
    : [
        for (final item in arrivals.items)
          if (!item.passed) (busId: item.busId, etaSeconds: item.etaSeconds),
      ];

final arrivalAlertHasBusProvider = Provider.autoDispose<bool>((ref) {
  final alert = ref.watch(arrivalAlertProvider);
  if (alert == null) return false;
  final arrivals = ref.watch(nextArrivalsProvider(alert.key));
  return ref
          .watch(arrivalAlertPolicyProvider)
          .closest(alert, arrivalCandidates(arrivals)) !=
      null;
});

final arrivalAlertMonitorProvider = Provider<void>((ref) {
  final alert = ref.watch(arrivalAlertProvider);
  if (alert == null) return;
  final controller = ref.read(arrivalAlertProvider.notifier);
  final gateway = ref.read(notificationGatewayProvider);
  final policy = ref.read(arrivalAlertPolicyProvider);
  final now = ref.read(wallClockProvider);

  if (policy.isExpired(alert, now())) {
    scheduleMicrotask(() => unawaited(controller.cancel()));
    return;
  }
  final expiry = Timer(
    alert.expiresAt.difference(now().toUtc()),
    () => unawaited(controller.cancel()),
  );
  ref.onDispose(expiry.cancel);

  var busy = false;
  AlertEstimate? last;

  Future<void> fire(ArrivalCandidate closest) async {
    busy = true;
    try {
      await gateway.show(
        id: arrivalAlertNotificationId,
        title: alert.title,
        body: policy.liveBody(alert, closest.etaSeconds),
      );
    } on Exception {
      busy = false;
      return;
    }
    if (ref.mounted) controller.finish();
  }

  void evaluate(NextArrivals arrivals) {
    if (busy || !ref.read(appVisibleProvider)) return;
    if (alert.scheduledAt != null) return;
    final closest = policy.closest(alert, arrivalCandidates(arrivals));
    if (closest == null) {
      if (arrivals.status == ArrivalsStatus.ready) last = null;
      return;
    }
    last = AlertEstimate(etaSeconds: closest.etaSeconds, at: now().toUtc());
    if (!policy.shouldFire(closest)) return;
    unawaited(fire(closest));
  }

  Future<void> resume() async {
    if (busy || alert.scheduledAt == null) return;
    busy = true;
    final settled = await controller.settleScheduled(alert);
    if (ref.mounted) controller.replaceIfCurrent(alert, settled);
  }

  Future<void> pause() async {
    if (busy || alert.scheduledAt != null) return;
    final plan = policy.schedule(alert, last, now());
    if (plan == null) return;
    busy = true;
    try {
      await gateway.schedule(
        id: arrivalAlertNotificationId,
        at: plan.at,
        title: alert.title,
        body: plan.body,
      );
    } on Exception {
      busy = false;
      return;
    }
    if (ref.mounted) controller.markScheduled(plan.at);
  }

  ref.listen(
    nextArrivalsProvider(alert.key),
    (_, next) => evaluate(next),
    fireImmediately: true,
  );
  ref.listen(appVisibleProvider, (_, visible) {
    if (visible) {
      unawaited(resume());
      evaluate(ref.read(nextArrivalsProvider(alert.key)));
    } else {
      unawaited(pause());
    }
  });
  if (ref.read(appVisibleProvider)) unawaited(resume());
});
