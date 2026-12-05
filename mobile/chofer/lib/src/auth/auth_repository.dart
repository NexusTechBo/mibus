import 'dart:convert';

import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import '../device/device_identity.dart';
import '../storage/local_db.dart';
import 'api_client.dart';
import 'driver_session.dart';
import 'session_store.dart';

final class RecentDriver {
  const RecentDriver({required this.ci, required this.name});

  final String ci;

  final String name;
}

sealed class LoginResult {
  const LoginResult();
}

final class LoginSucceeded extends LoginResult {
  const LoginSucceeded(this.session);

  final DriverSession session;
}

final class LoginNeedsTenant extends LoginResult {
  const LoginNeedsTenant(this.tenants);

  final List<DriverTenantOption> tenants;
}

final class LoginFailed extends LoginResult {
  const LoginFailed(this.message);

  final String message;
}

final class AuthRepository {
  AuthRepository({
    required this._client,
    required this._store,
    required this._kv,
    required this._device,
    this._now = DateTime.now,
  });

  static const String saveFailedMessage =
      'No se pudo guardar la sesión en este celular. Intenta de nuevo.';

  static const String recentDriversKey = 'recentDrivers';

  static const int maxRecentDrivers = 5;

  final DriverAuthClient _client;
  final SessionStore _store;
  final KeyValueStore _kv;
  final DeviceIdentity _device;
  final DateTime Function() _now;

  Future<DriverSession?> currentSession() => _store.read();

  Future<LoginResult> login({
    required String ci,
    required String pin,
    String? tenantSlug,
  }) async {
    final normalizedCi = normalizeCi(ci);
    final DriverSessionResponse response;
    try {
      response = await guardApi(
        () => _client.driverLogin(
          body: DriverLoginRequest(
            ci: normalizedCi,
            pin: pin,
            deviceId: _device.deviceId,
            deviceModel: _device.deviceModel,
            tenantSlug: tenantSlug,
          ),
        ),
      );
    } on ApiProblem catch (problem) {
      if (problem.hasType('tenant-selection-required')) {
        final tenants = [
          for (final item in problem.listExtension('tenants'))
            if (item['slug'] case final String slug)
              DriverTenantOption(
                slug: slug,
                name: item['name'] is String ? item['name'] as String : slug,
              ),
        ];
        if (tenants.isNotEmpty) return LoginNeedsTenant(tenants);
      }
      return LoginFailed(loginErrorMessage(problem));
    } on Exception {
      return const LoginFailed('No se pudo ingresar. Intenta de nuevo.');
    }
    final session = DriverSession.fromResponse(response, receivedAt: _now());
    try {
      await _store.write(session);
    } on Exception {
      return const LoginFailed(saveFailedMessage);
    }
    try {
      _rememberDriver(RecentDriver(ci: normalizedCi, name: session.driverName));
    } on Exception catch (_) {}
    return LoginSucceeded(session);
  }

  Future<void> logout() async {
    final session = await _store.read();
    await _store.clear();
    if (session == null) return;
    try {
      await guardApi(
        () => _client.driverLogout(
          body: DriverLogoutRequest(refreshToken: session.refreshToken),
        ),
      );
    } on ApiProblem catch (_) {}
  }

  List<RecentDriver> recentDrivers() {
    final raw = _kv.read(recentDriversKey);
    if (raw == null) return const [];
    try {
      final decoded = jsonDecode(raw);
      if (decoded is! List) return const [];
      return [
        for (final item in decoded)
          if (item case {'ci': final String ci, 'name': final String name})
            RecentDriver(ci: ci, name: name),
      ];
    } on FormatException {
      return const [];
    }
  }

  void _rememberDriver(RecentDriver driver) {
    final updated = [
      driver,
      for (final existing in recentDrivers())
        if (existing.ci != driver.ci) existing,
    ].take(maxRecentDrivers);
    _kv.write(
      recentDriversKey,
      jsonEncode([
        for (final item in updated) {'ci': item.ci, 'name': item.name},
      ]),
    );
  }
}

String normalizeCi(String ci) =>
    ci.replaceAll(RegExp(r'\s+'), '').toUpperCase();

String loginErrorMessage(ApiProblem problem) {
  if (problem.isNetworkError) {
    return 'No hay conexión con MiBus. Revisa tus datos móviles e intenta de '
        'nuevo.';
  }
  return switch (problem.type) {
    'invalid-credentials' =>
      'CI o PIN incorrecto. Tras varios intentos la cuenta se bloquea 15 '
          'minutos.',
    'device-not-linked' =>
      'Este celular no está vinculado a tu cuenta. Pide a la central que '
          'desvincule el anterior.',
    'driver-suspended' => 'Tu cuenta está suspendida. Habla con la central.',
    'tenant-suspended' => 'La central está suspendida en MiBus.',
    'too-many-requests' => switch (problem.retryAfter) {
      final Duration wait => 'Demasiados intentos. Espera ${wait.inSeconds} s.',
      null => 'Demasiados intentos. Espera un momento.',
    },
    _ => 'No se pudo ingresar. Intenta de nuevo.',
  };
}
