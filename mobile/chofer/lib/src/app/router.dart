import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';

import '../auth/auth_controller.dart';
import '../auth/login_screen.dart';
import '../auth/tenant_screen.dart';
import '../history/history_screen.dart';
import '../permissions/permission_providers.dart';
import '../permissions/permissions_screen.dart';
import '../shift/choose_bus_screen.dart';
import '../shift/en_route_screen.dart';
import '../shift/shift_controller.dart';
import '../shift/start_shift_screen.dart';
import '../tracking/diagnostics_screen.dart';
import 'routes.dart';
import 'splash_screen.dart';

const Set<String> _offShiftOnly = {
  AppRoutes.splash,
  AppRoutes.login,
  AppRoutes.tenant,
  AppRoutes.startShift,
  AppRoutes.chooseBus,
};

String? redirectFor({
  required AuthState auth,
  required String path,
  required bool hasPendingTenantSelection,
  required bool Function() onboardingPending,
  bool onShift = false,
}) {
  final inLogin = path == AppRoutes.login || path == AppRoutes.tenant;
  return switch (auth) {
    AuthLoading() => path == AppRoutes.splash ? null : AppRoutes.splash,
    SignedOut() when path == AppRoutes.tenant && !hasPendingTenantSelection =>
      AppRoutes.login,
    SignedOut() => inLogin ? null : AppRoutes.login,
    SignedIn() when onboardingPending() =>
      path == AppRoutes.permissions ? null : AppRoutes.permissions,
    SignedIn() when onShift =>
      _offShiftOnly.contains(path) ? AppRoutes.enRoute : null,
    SignedIn() =>
      inLogin || path == AppRoutes.splash || path == AppRoutes.enRoute
          ? AppRoutes.startShift
          : null,
  };
}

final routerProvider = Provider<GoRouter>((ref) {
  final refresh = ValueNotifier<int>(0);
  ref.listen(authControllerProvider, (_, _) => refresh.value++);
  ref.listen(pendingTenantSelectionProvider, (_, _) => refresh.value++);
  ref.listen(onboardingProvider, (_, _) => refresh.value++);
  ref.listen(
    shiftControllerProvider.select((state) => state.onShift),
    (_, _) => refresh.value++,
  );

  final router = GoRouter(
    initialLocation: AppRoutes.splash,
    refreshListenable: refresh,
    redirect: (context, state) => redirectFor(
      auth: ref.read(authControllerProvider),
      path: state.uri.path,
      hasPendingTenantSelection:
          ref.read(pendingTenantSelectionProvider) != null,
      onboardingPending: () => !ref.read(onboardingProvider),
      onShift: ref.read(shiftControllerProvider).onShift,
    ),
    routes: [
      GoRoute(
        path: AppRoutes.splash,
        builder: (context, state) => const SplashScreen(),
      ),
      GoRoute(
        path: AppRoutes.login,
        builder: (context, state) => const LoginScreen(),
        routes: [
          GoRoute(
            path: 'central',
            builder: (context, state) => const TenantScreen(),
          ),
        ],
      ),
      GoRoute(
        path: AppRoutes.permissions,
        builder: (context, state) => const PermissionsScreen(),
      ),
      GoRoute(
        path: AppRoutes.startShift,
        builder: (context, state) => const StartShiftScreen(),
        routes: [
          GoRoute(
            path: 'bus',
            builder: (context, state) => const ChooseBusScreen(),
          ),
        ],
      ),
      GoRoute(
        path: AppRoutes.enRoute,
        builder: (context, state) => const EnRouteScreen(),
      ),
      GoRoute(
        path: AppRoutes.history,
        builder: (context, state) => const HistoryScreen(),
      ),
      GoRoute(
        path: AppRoutes.diagnostics,
        builder: (context, state) => const DiagnosticsScreen(),
      ),
    ],
  );
  ref.onDispose(() {
    router.dispose();
    refresh.dispose();
  });
  return router;
});
