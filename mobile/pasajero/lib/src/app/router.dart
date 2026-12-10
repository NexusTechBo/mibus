import 'package:flutter/foundation.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../fares/fares_screen.dart';
import '../lines/lines_screen.dart';
import '../map/map_screen.dart';
import '../poc/poc_route.dart';
import 'home_shell.dart';
import 'routes.dart';

final routerProvider = Provider<GoRouter>((ref) {
  final router = GoRouter(
    initialLocation: AppRoutes.map,
    routes: [
      StatefulShellRoute.indexedStack(
        builder: (context, state, navigationShell) =>
            HomeShell(navigationShell: navigationShell),
        branches: [
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.map,
                builder: (context, state) => const MapScreen(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.lines,
                builder: (context, state) => const LinesScreen(),
              ),
            ],
          ),
          StatefulShellBranch(
            routes: [
              GoRoute(
                path: AppRoutes.fares,
                builder: (context, state) => const FaresScreen(),
              ),
            ],
          ),
        ],
      ),
      if (!kReleaseMode)
        GoRoute(
          path: AppRoutes.dev,
          builder: (context, state) => const PocRoute(),
        ),
    ],
  );
  ref.onDispose(router.dispose);
  return router;
});
