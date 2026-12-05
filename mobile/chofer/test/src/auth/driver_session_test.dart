import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/driver_session.dart';
import 'package:mibus_core/api.dart';

import 'fakes.dart';

String _jwt(Map<String, Object?> payload) {
  String part(Map<String, Object?> json) =>
      base64Url.encode(utf8.encode(jsonEncode(json))).replaceAll('=', '');
  return '${part({'alg': 'HS256'})}.${part(payload)}.firma';
}

void main() {
  group('DriverSession.fromResponse', () {
    test('uses the local reception time plus the token lifetime', () {
      final serverNow = DateTime.utc(2026, 12, 4, 14, 30);
      final phoneNow = DateTime.utc(2026, 12, 4, 14, 10);
      final response = DriverSessionResponse.fromJson({
        ...sessionJson(accessToken: 'x', refreshToken: 'r'),
        'accessToken': _jwt({
          'iat': serverNow.millisecondsSinceEpoch ~/ 1000,
          'exp':
              serverNow
                  .add(const Duration(minutes: 15))
                  .millisecondsSinceEpoch ~/
              1000,
        }),
        'accessTokenExpiresAt': serverNow
            .add(const Duration(minutes: 15))
            .toIso8601String(),
        'refreshTokenExpiresAt': serverNow
            .add(const Duration(days: 30))
            .toIso8601String(),
      });

      final session = DriverSession.fromResponse(
        response,
        receivedAt: phoneNow,
      );

      expect(
        session.accessTokenExpiresAt,
        phoneNow.add(const Duration(minutes: 15)),
      );
      expect(
        session.refreshTokenExpiresAt,
        phoneNow.add(const Duration(days: 30)),
      );
      expect(
        session.accessTokenExpiresWithin(const Duration(seconds: 60), phoneNow),
        isFalse,
      );
    });

    test('falls back to the absolute times when the token is not a JWT', () {
      final response = DriverSessionResponse.fromJson(
        sessionJson(accessToken: 'opaco', refreshToken: 'r'),
      );

      final session = DriverSession.fromResponse(
        response,
        receivedAt: DateTime.utc(2026, 1, 1),
      );

      expect(
        session.accessTokenExpiresAt,
        fixedNow.add(const Duration(minutes: 15)),
      );
    });
  });

  group('jwtIssuedAt', () {
    test('reads iat from the payload', () {
      expect(jwtIssuedAt(_jwt({'iat': 1764856800})), isNotNull);
      expect(
        jwtIssuedAt(_jwt({'iat': 1764856800})),
        DateTime.fromMillisecondsSinceEpoch(1764856800000, isUtc: true),
      );
    });

    test('returns null for malformed tokens', () {
      expect(jwtIssuedAt('a.b'), isNull);
      expect(jwtIssuedAt('a.%%%.c'), isNull);
      expect(jwtIssuedAt(_jwt({'sub': 'x'})), isNull);
    });
  });
}
