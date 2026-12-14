import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../about/about_screen.dart';
import '../fares/fares_screen.dart';
import '../home/home_screen.dart';
import '../lines/line_detail_screen.dart';
import '../lines/line_map_screen.dart';
import '../lines/lines_screen.dart';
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
                builder: (context, state) => const HomeScreen(),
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
                builder: (context, state) => FaresScreen(
                  lineId:
                      state.uri.queryParameters[AppRoutes.fareLineParameter],
                ),
              ),
            ],
          ),
        ],
      ),
      GoRoute(
        path: AppRoutes.lineDetailPattern,
        builder: (context, state) => LineDetailScreen(
          lineId: state.pathParameters['id']!,
          initialDirection: directionFromQuery(
            state.uri.queryParameters['dir'],
          ),
        ),
      ),
      GoRoute(
        path: AppRoutes.about,
        builder: (context, state) => const AboutScreen(),
      ),
      GoRoute(
        path: AppRoutes.lineMapPattern,
        builder: (context, state) => LineMapScreen(
          lineId: state.pathParameters['id']!,
          direction: directionFromQuery(state.uri.queryParameters['dir']),
        ),
      ),
    ],
  );
  ref.onDispose(router.dispose);
  return router;
});
