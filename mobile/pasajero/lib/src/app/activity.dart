import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'router.dart';

bool isVisibleLifecycleState(AppLifecycleState? state) => switch (state) {
  null || AppLifecycleState.resumed || AppLifecycleState.inactive => true,
  AppLifecycleState.hidden ||
  AppLifecycleState.paused ||
  AppLifecycleState.detached => false,
};

final appVisibleProvider = NotifierProvider<AppVisibleController, bool>(
  AppVisibleController.new,
);

class AppVisibleController extends Notifier<bool> {
  @override
  bool build() {
    final listener = AppLifecycleListener(
      onStateChange: (lifecycle) => state = isVisibleLifecycleState(lifecycle),
    );
    ref.onDispose(listener.dispose);
    return isVisibleLifecycleState(WidgetsBinding.instance.lifecycleState);
  }
}

final currentPathProvider = NotifierProvider<CurrentPathController, String>(
  CurrentPathController.new,
);

class CurrentPathController extends Notifier<String> {
  @override
  String build() {
    final delegate = ref.watch(routerProvider).routerDelegate;
    String read() => delegate.currentConfiguration.uri.path;
    void update() => state = read();
    delegate.addListener(update);
    ref.onDispose(() => delegate.removeListener(update));
    return read();
  }
}

final routeActiveProvider = Provider.family<bool, String>(
  (ref, path) =>
      ref.watch(appVisibleProvider) && ref.watch(currentPathProvider) == path,
);
