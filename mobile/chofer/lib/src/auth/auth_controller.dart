import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart';

import '../app/providers.dart';
import '../tracking/sqlite_position_queue.dart';
import 'auth_repository.dart';
import 'driver_session.dart';
import 'token_refresher.dart';

sealed class AuthState {
  const AuthState();
}

final class AuthLoading extends AuthState {
  const AuthLoading();
}

final class SignedOut extends AuthState {
  const SignedOut([this.notice]);

  final String? notice;
}

final class SignedIn extends AuthState {
  const SignedIn(this.session);

  final DriverSession session;
}

final authControllerProvider = NotifierProvider<AuthController, AuthState>(
  AuthController.new,
);

final class AuthController extends Notifier<AuthState> {
  @override
  AuthState build() {
    unawaited(_restore());
    return const AuthLoading();
  }

  Future<void> _restore() async {
    final session = await ref.read(authRepositoryProvider).currentSession();
    if (state is! AuthLoading) return;
    state = session == null ? const SignedOut() : SignedIn(session);
  }

  void signedIn(DriverSession session) => state = SignedIn(session);

  Future<void> logout() async {
    final current = state;
    try {
      await ref.read(stopTrackingProvider)();
    } on Exception catch (_) {}
    if (current is SignedIn) {
      try {
        SqlitePositionQueue.clearDriver(
          ref.read(localDbProvider),
          current.session.driverId,
        );
      } on Exception catch (_) {}
    }
    await ref.read(authRepositoryProvider).logout();
    state = const SignedOut();
  }

  void sessionEnded(SessionEndReason reason) {
    if (state is SignedOut) return;
    state = SignedOut(reason.message);
  }
}

final class PendingTenantSelection {
  const PendingTenantSelection({
    required this.ci,
    required this.pin,
    required this.tenants,
  });

  final String ci;

  final String pin;

  final List<DriverTenantOption> tenants;
}

final pendingTenantSelectionProvider =
    NotifierProvider<PendingTenantSelectionController, PendingTenantSelection?>(
      PendingTenantSelectionController.new,
    );

final class PendingTenantSelectionController
    extends Notifier<PendingTenantSelection?> {
  @override
  PendingTenantSelection? build() => null;

  void set(PendingTenantSelection selection) => state = selection;

  void clear() => state = null;
}

final pendingPositionsProvider = Provider.autoDispose<int>((ref) {
  final auth = ref.watch(authControllerProvider);
  if (auth is! SignedIn) return 0;
  try {
    return SqlitePositionQueue.pendingFor(
      ref.watch(localDbProvider),
      auth.session.driverId,
    );
  } on Exception {
    return 0;
  }
});

final recentDriversProvider = Provider.autoDispose<List<RecentDriver>>(
  (ref) => ref.watch(authRepositoryProvider).recentDrivers(),
);
