import 'dart:async';

import 'package:mibus_core/mibus_core.dart';

import 'driver_session.dart';
import 'session_store.dart';

enum SessionEndReason {
  signedOut,
  invalidRefreshToken,
  deviceNotLinked,
  driverSuspended,
  tenantSuspended;

  static SessionEndReason? fromProblemType(String? type) => switch (type) {
    'invalid-refresh-token' => invalidRefreshToken,
    'device-not-linked' => deviceNotLinked,
    'driver-suspended' => driverSuspended,
    'tenant-suspended' => tenantSuspended,
    _ => null,
  };

  String get message => switch (this) {
    signedOut => 'Tu sesión se cerró. Vuelve a ingresar con tu PIN.',
    invalidRefreshToken => 'Tu sesión venció. Vuelve a ingresar con tu PIN.',
    deviceNotLinked =>
      'Este celular ya no está vinculado a tu cuenta. Habla con la central.',
    driverSuspended => 'Tu cuenta está suspendida. Habla con la central.',
    tenantSuspended => 'La central está suspendida en MiBus.',
  };
}

final class SessionEndedException implements Exception {
  const SessionEndedException(this.reason);

  final SessionEndReason reason;

  @override
  String toString() => 'SessionEndedException(${reason.name})';
}

final class TokenRefreshUnavailableException implements Exception {
  const TokenRefreshUnavailableException([this.cause]);

  final Object? cause;

  @override
  String toString() => 'No se pudo renovar la sesión: $cause';
}

typedef RefreshCall = Future<DriverSession> Function(
  String refreshToken,
  String deviceId,
);

final class TokenRefresher {
  TokenRefresher({
    required this._store,
    required this._refresh,
    required this._deviceId,
    this._now = DateTime.now,
    this._sleep = _defaultSleep,
    this.proactiveMargin = const Duration(seconds: 60),
    this.conflictDelay = const Duration(milliseconds: 500),
    this.maxConflictRetries = 3,
    this._onSessionEnded,
  });

  final SessionStore _store;
  final RefreshCall _refresh;
  final String _deviceId;
  final DateTime Function() _now;
  final Future<void> Function(Duration) _sleep;
  final void Function(SessionEndReason reason)? _onSessionEnded;

  final Duration proactiveMargin;

  final Duration conflictDelay;

  final int maxConflictRetries;

  Future<DriverSession>? _inFlight;

  bool _endNotified = false;

  Future<String> validAccessToken() async {
    final session = await _readOrEnd();
    if (!session.accessTokenExpiresWithin(proactiveMargin, _now())) {
      return session.accessToken;
    }
    try {
      return (await _refreshOnce(null)).accessToken;
    } on TokenRefreshUnavailableException {
      if (!session.isAccessTokenExpired(_now())) return session.accessToken;
      rethrow;
    }
  }

  Future<String> accessTokenAfterUnauthorized(String rejectedToken) async {
    final session = await _readOrEnd();
    if (session.accessToken != rejectedToken &&
        !session.accessTokenExpiresWithin(proactiveMargin, _now())) {
      return session.accessToken;
    }
    return (await _refreshOnce(rejectedToken)).accessToken;
  }

  Future<DriverSession> _refreshOnce(String? rejectedToken) {
    final running = _inFlight;
    if (running != null) return running;
    final future = _refreshFromStore(rejectedToken);
    _inFlight = future;
    return future.whenComplete(() => _inFlight = null);
  }

  Future<DriverSession> _refreshFromStore(String? rejectedToken) async {
    for (var attempt = 0; ; attempt++) {
      final session = await _readOrEnd();
      if (attempt == 0 &&
          session.accessToken != rejectedToken &&
          !session.accessTokenExpiresWithin(proactiveMargin, _now())) {
        return session;
      }
      try {
        final renewed = await _refresh(session.refreshToken, _deviceId);
        final stored = await _readOrEnd();
        if (stored.refreshToken != session.refreshToken) return stored;
        await _store.write(renewed);
        return renewed;
      } on ApiProblem catch (problem) {
        final reason = SessionEndReason.fromProblemType(problem.type);
        if (reason != null) {
          await _end(reason);
          throw SessionEndedException(reason);
        }
        if (!problem.hasType('refresh-conflict')) {
          throw TokenRefreshUnavailableException(problem);
        }
        if (attempt >= maxConflictRetries) {
          throw TokenRefreshUnavailableException(problem);
        }
        await _sleep(conflictDelay);
        final latest = await _readOrEnd();
        if (latest.refreshToken != session.refreshToken &&
            !latest.accessTokenExpiresWithin(proactiveMargin, _now())) {
          return latest;
        }
      } on SessionEndedException {
        rethrow;
      } on Exception catch (error) {
        throw TokenRefreshUnavailableException(error);
      }
    }
  }

  Future<DriverSession> _readOrEnd() async {
    final session = await _store.read();
    if (session == null) {
      _notifyEnded(SessionEndReason.signedOut);
      throw const SessionEndedException(SessionEndReason.signedOut);
    }
    _endNotified = false;
    return session;
  }

  Future<void> _end(SessionEndReason reason) async {
    await _store.clear();
    _notifyEnded(reason);
  }

  void _notifyEnded(SessionEndReason reason) {
    if (_endNotified) return;
    _endNotified = true;
    _onSessionEnded?.call(reason);
  }

  static Future<void> _defaultSleep(Duration duration) =>
      Future<void>.delayed(duration);
}
