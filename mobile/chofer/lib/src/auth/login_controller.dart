import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../app/providers.dart';
import 'auth_controller.dart';
import 'auth_repository.dart';

final class LoginFormState {
  const LoginFormState({this.busy = false, this.error});

  final bool busy;

  final String? error;
}

final loginControllerProvider =
    NotifierProvider.autoDispose<LoginController, LoginFormState>(
      LoginController.new,
    );

final class LoginController extends Notifier<LoginFormState> {
  @override
  LoginFormState build() => const LoginFormState();

  Future<LoginResult?> submit({
    required String ci,
    required String pin,
    String? tenantSlug,
  }) async {
    if (state.busy) return null;
    state = const LoginFormState(busy: true);
    final LoginResult result;
    try {
      result = await ref
          .read(authRepositoryProvider)
          .login(ci: ci, pin: pin, tenantSlug: tenantSlug);
    } finally {
      if (ref.mounted && state.busy) state = const LoginFormState();
    }
    if (!ref.mounted) return result;
    switch (result) {
      case LoginSucceeded(:final session):
        ref.read(pendingTenantSelectionProvider.notifier).clear();
        state = const LoginFormState();
        ref.read(authControllerProvider.notifier).signedIn(session);
      case LoginNeedsTenant(:final tenants):
        ref
            .read(pendingTenantSelectionProvider.notifier)
            .set(
              PendingTenantSelection(
                ci: normalizeCi(ci),
                pin: pin,
                tenants: tenants,
              ),
            );
        state = const LoginFormState();
      case LoginFailed(:final message):
        if (tenantSlug != null) {
          ref.read(pendingTenantSelectionProvider.notifier).clear();
        }
        state = LoginFormState(error: message);
    }
    return result;
  }

  void clearError() {
    if (state.error != null) state = const LoginFormState();
  }
}
