import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../app/providers.dart';
import 'manufacturer_guide.dart';
import 'permission_flow.dart';
import 'permission_gateway.dart';

final permissionGatewayProvider = Provider<PermissionGateway>(
  (ref) => const PluginPermissionGateway(),
);

final permissionFlowProvider = Provider<PermissionFlow>(
  (ref) => PermissionFlow(ref.watch(permissionGatewayProvider)),
);

final manufacturerGuideProvider = Provider<ManufacturerGuide>(
  (ref) => ManufacturerGuide.forManufacturer(
    ref.watch(deviceIdentityProvider).manufacturer,
  ),
);

final permissionSummaryProvider =
    AsyncNotifierProvider<PermissionSummaryController, PermissionSummary>(
      PermissionSummaryController.new,
    );

final class PermissionSummaryController
    extends AsyncNotifier<PermissionSummary> {
  @override
  Future<PermissionSummary> build() =>
      ref.watch(permissionFlowProvider).check();

  Future<PermissionSummary?> refresh() async {
    try {
      final summary = await ref.read(permissionFlowProvider).check();
      state = AsyncData(summary);
      return summary;
    } on Exception catch (error, stack) {
      state = AsyncError(error, stack);
      return null;
    }
  }

  Future<PermissionSummary> perform(PermissionStep step) async {
    final summary = await ref.read(permissionFlowProvider).perform(step);
    state = AsyncData(summary);
    return summary;
  }
}

final onboardingProvider = NotifierProvider<OnboardingController, bool>(
  OnboardingController.new,
);

final class OnboardingController extends Notifier<bool> {
  static const String completedAtKey = 'onboardingCompletedAt';

  @override
  bool build() {
    try {
      return ref.watch(keyValueStoreProvider).read(completedAtKey) != null;
    } on Exception {
      return false;
    }
  }

  void complete() {
    try {
      ref
          .read(keyValueStoreProvider)
          .write(completedAtKey, DateTime.now().toUtc().toIso8601String());
    } on Exception catch (_) {}
    state = true;
  }
}
