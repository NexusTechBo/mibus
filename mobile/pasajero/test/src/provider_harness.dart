import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_pasajero/src/app/activity.dart';
import 'package:mibus_pasajero/src/app/routes.dart';

import 'fakes.dart';

final testPathProvider = NotifierProvider<TestPathController, String>(
  TestPathController.new,
);

final class TestPathController extends Notifier<String> {
  @override
  String build() => AppRoutes.map;

  void go(String path) => state = path;
}

extension ProviderHarness on AppHarness {
  Future<ProviderContainer> mountContainer(
    WidgetTester tester, {
    String path = AppRoutes.map,
    List<Override> overrides = const [],
  }) async {
    final created = createContainer(path: path, overrides: overrides);
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: created,
        child: const SizedBox.shrink(),
      ),
    );
    return created;
  }

  Future<void> unmountContainer(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox.shrink());
    container.dispose();
    await tester.pump(const Duration(minutes: 1));
  }

  ProviderContainer createContainer({
    String path = AppRoutes.map,
    List<Override> overrides = const [],
  }) {
    final created = ProviderContainer(
      overrides: [
        ...this.overrides,
        currentPathProvider.overrideWith((ref) => ref.watch(testPathProvider)),
        ...overrides,
      ],
    );
    created.read(testPathProvider.notifier).go(path);
    container = created;
    return created;
  }

  void go(String path) => container.read(testPathProvider.notifier).go(path);
}

void sendToBackground(WidgetTester tester) {
  for (final state in [
    AppLifecycleState.inactive,
    AppLifecycleState.hidden,
    AppLifecycleState.paused,
  ]) {
    tester.binding.handleAppLifecycleStateChanged(state);
  }
}

void bringToForeground(WidgetTester tester) {
  for (final state in [
    AppLifecycleState.hidden,
    AppLifecycleState.inactive,
    AppLifecycleState.resumed,
  ]) {
    tester.binding.handleAppLifecycleStateChanged(state);
  }
}
