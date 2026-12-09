import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/app/router.dart';
import 'package:mibus_chofer/src/app/routes.dart';
import 'package:mibus_chofer/src/auth/auth_controller.dart';

import '../auth/fakes.dart';

void main() {
  String? redirect(
    AuthState auth,
    String path, {
    bool pendingTenant = false,
    bool onboardingPending = false,
  }) => redirectFor(
    auth: auth,
    path: path,
    hasPendingTenantSelection: pendingTenant,
    onboardingPending: () => onboardingPending,
  );

  group('redirectFor', () {
    test('while the session loads every route goes to the splash', () {
      expect(redirect(const AuthLoading(), AppRoutes.splash), isNull);
      expect(
        redirect(const AuthLoading(), AppRoutes.startShift),
        AppRoutes.splash,
      );
      expect(redirect(const AuthLoading(), AppRoutes.login), AppRoutes.splash);
    });

    test('without a session everything goes to login', () {
      for (final path in [
        AppRoutes.splash,
        AppRoutes.startShift,
        AppRoutes.history,
      ]) {
        expect(redirect(const SignedOut(), path), AppRoutes.login);
      }
      expect(redirect(const SignedOut(), AppRoutes.login), isNull);
    });

    test('the tenant screen needs a pending selection', () {
      expect(redirect(const SignedOut(), AppRoutes.tenant), AppRoutes.login);
      expect(
        redirect(const SignedOut(), AppRoutes.tenant, pendingTenant: true),
        isNull,
      );
    });

    test('with a session login and splash go to start shift', () {
      final signedIn = SignedIn(sessionWith());
      expect(redirect(signedIn, AppRoutes.splash), AppRoutes.startShift);
      expect(redirect(signedIn, AppRoutes.login), AppRoutes.startShift);
      expect(redirect(signedIn, AppRoutes.tenant), AppRoutes.startShift);
      expect(redirect(signedIn, AppRoutes.startShift), isNull);
      expect(redirect(signedIn, AppRoutes.history), isNull);
      expect(redirect(signedIn, AppRoutes.permissions), isNull);
    });

    test('a pending onboarding sends every route to permissions', () {
      final signedIn = SignedIn(sessionWith());
      for (final path in [
        AppRoutes.splash,
        AppRoutes.login,
        AppRoutes.startShift,
        AppRoutes.history,
      ]) {
        expect(
          redirect(signedIn, path, onboardingPending: true),
          AppRoutes.permissions,
        );
      }
      expect(
        redirect(signedIn, AppRoutes.permissions, onboardingPending: true),
        isNull,
      );
    });
  });
}
