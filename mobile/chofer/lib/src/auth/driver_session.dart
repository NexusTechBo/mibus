import 'dart:convert';

import 'package:mibus_core/api.dart';

final class DriverSession {
  const DriverSession({
    required this.accessToken,
    required this.accessTokenExpiresAt,
    required this.refreshToken,
    required this.refreshTokenExpiresAt,
    required this.driverId,
    required this.driverName,
    required this.tenantId,
    required this.tenantName,
  });

  factory DriverSession.fromResponse(
    DriverSessionResponse response, {
    required DateTime receivedAt,
  }) {
    final received = receivedAt.toUtc();
    final serverNow = jwtIssuedAt(response.accessToken) ?? received;
    DateTime local(DateTime serverInstant) =>
        received.add(serverInstant.toUtc().difference(serverNow));
    return DriverSession(
      accessToken: response.accessToken,
      accessTokenExpiresAt: local(response.accessTokenExpiresAt),
      refreshToken: response.refreshToken,
      refreshTokenExpiresAt: local(response.refreshTokenExpiresAt),
      driverId: response.driver.id,
      driverName: response.driver.fullName,
      tenantId: response.driver.tenant.id,
      tenantName: response.driver.tenant.name,
    );
  }

  factory DriverSession.fromJson(Map<String, Object?> json) {
    String text(String key) {
      final value = json[key];
      if (value is String && value.isNotEmpty) return value;
      throw FormatException('Sesión guardada sin "$key"', json);
    }

    DateTime instant(String key) {
      final parsed = DateTime.tryParse(text(key));
      if (parsed == null) {
        throw FormatException('Sesión guardada con "$key" inválido', json);
      }
      return parsed.toUtc();
    }

    return DriverSession(
      accessToken: text('accessToken'),
      accessTokenExpiresAt: instant('accessTokenExpiresAt'),
      refreshToken: text('refreshToken'),
      refreshTokenExpiresAt: instant('refreshTokenExpiresAt'),
      driverId: text('driverId'),
      driverName: text('driverName'),
      tenantId: text('tenantId'),
      tenantName: text('tenantName'),
    );
  }

  final String accessToken;

  final DateTime accessTokenExpiresAt;

  final String refreshToken;

  final DateTime refreshTokenExpiresAt;

  final String driverId;

  final String driverName;

  final String tenantId;

  final String tenantName;

  String get firstName => driverName.trim().split(RegExp(r'\s+')).first;

  bool accessTokenExpiresWithin(Duration margin, DateTime now) =>
      !accessTokenExpiresAt.isAfter(now.toUtc().add(margin));

  bool isAccessTokenExpired(DateTime now) =>
      !accessTokenExpiresAt.isAfter(now.toUtc());

  Map<String, Object?> toJson() => {
    'accessToken': accessToken,
    'accessTokenExpiresAt': accessTokenExpiresAt.toUtc().toIso8601String(),
    'refreshToken': refreshToken,
    'refreshTokenExpiresAt': refreshTokenExpiresAt.toUtc().toIso8601String(),
    'driverId': driverId,
    'driverName': driverName,
    'tenantId': tenantId,
    'tenantName': tenantName,
  };
}

DateTime? jwtIssuedAt(String token) {
  final parts = token.split('.');
  if (parts.length != 3) return null;
  try {
    final payload = jsonDecode(
      utf8.decode(base64Url.decode(base64Url.normalize(parts[1]))),
    );
    if (payload case {'iat': final num iat}) {
      return DateTime.fromMillisecondsSinceEpoch(
        (iat * 1000).round(),
        isUtc: true,
      );
    }
    return null;
  } on FormatException {
    return null;
  }
}
