import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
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

Uri visibleLocation(RouteMatchList configuration) {
  final top = configuration.lastOrNull;
  return top is ImperativeRouteMatch ? top.matches.uri : configuration.uri;
}

final currentLocationProvider =
    NotifierProvider<CurrentLocationController, Uri>(
      CurrentLocationController.new,
    );

class CurrentLocationController extends Notifier<Uri> {
  @override
  Uri build() {
    final delegate = ref.watch(routerProvider).routerDelegate;
    Uri read() => visibleLocation(delegate.currentConfiguration);
    void update() => state = read();
    delegate.addListener(update);
    ref.onDispose(() => delegate.removeListener(update));
    return read();
  }
}

final currentPathProvider = Provider<String>(
  (ref) => ref.watch(currentLocationProvider).path,
);

final routeActiveProvider = Provider.family<bool, String>(
  (ref, path) =>
      ref.watch(appVisibleProvider) && ref.watch(currentPathProvider) == path,
);
