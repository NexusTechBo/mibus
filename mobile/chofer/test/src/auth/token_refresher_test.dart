import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/api_client.dart';
import 'package:mibus_chofer/src/auth/session_store.dart';
import 'package:mibus_chofer/src/auth/token_refresher.dart';
import 'package:mibus_core/api.dart';

import 'fakes.dart';

const _refreshPath = '/driver/auth/refresh';

void main() {
  late FakeApiServer server;
  late MemorySecureStore secure;
  late SessionStore store;
  late List<SessionEndReason> ended;

  setUp(() async {
    server = await FakeApiServer.start();
    secure = MemorySecureStore();
    store = SessionStore(secure);
    ended = [];
  });

  tearDown(() => server.close());

  TokenRefresher refresher({
    int maxConflictRetries = 3,
    Future<void> Function(Duration)? sleep,
  }) => TokenRefresher(
    store: store,
    refresh: refreshCallFor(DriverAuthClient(createPublicDio(server.baseUri))),
    deviceId: 'device-1',
    now: () => fixedNow,
    sleep: sleep ?? (_) async {},
    maxConflictRetries: maxConflictRetries,
    onSessionEnded: ended.add,
  );

  void refreshSucceedsWith(String access, String refresh) {
    server.handlers['POST $_refreshPath'] = (_) =>
        FakeReply(200, sessionJson(accessToken: access, refreshToken: refresh));
  }

  group('validAccessToken', () {
    test('returns the stored token without calling the server', () async {
      await store.write(sessionWith());

      expect(await refresher().validAccessToken(), 'access-1');
      expect(server.requests, isEmpty);
    });

    test('renews proactively when the token expires within 60 s', () async {
      await store.write(
        sessionWith(accessValidFor: const Duration(seconds: 59)),
      );
      refreshSucceedsWith('access-2', 'refresh-2');

      final token = await refresher().validAccessToken();

      expect(token, 'access-2');
      final saved = await store.read();
      expect(saved?.accessToken, 'access-2');
      expect(saved?.refreshToken, 'refresh-2');
      expect(server.requestsTo(_refreshPath).single.body, {
        'refreshToken': 'refresh-1',
        'deviceId': 'device-1',
      });
    });

    test('always renews with the refresh token read right before', () async {
      final subject = refresher();
      await store.write(sessionWith(accessValidFor: Duration.zero));
      refreshSucceedsWith('access-2', 'refresh-2');
      await subject.validAccessToken();

      await store.write(
        sessionWith(
          accessToken: 'access-other',
          refreshToken: 'refresh-from-other-isolate',
          accessValidFor: Duration.zero,
        ),
      );
      refreshSucceedsWith('access-3', 'refresh-3');
      await subject.validAccessToken();

      expect(
        [
          for (final request in server.requestsTo(_refreshPath))
            request.body?['refreshToken'],
        ],
        ['refresh-1', 'refresh-from-other-isolate'],
      );
    });

    test('shares one refresh between simultaneous callers', () async {
      await store.write(sessionWith(accessValidFor: Duration.zero));
      final release = Completer<void>();
      server.handlers['POST $_refreshPath'] = (_) async {
        await release.future;
        return FakeReply(
          200,
          sessionJson(accessToken: 'access-2', refreshToken: 'refresh-2'),
        );
      };
      final subject = refresher();

      final first = subject.validAccessToken();
      final second = subject.validAccessToken();
      await Future<void>.delayed(const Duration(milliseconds: 50));
      release.complete();

      expect(await Future.wait([first, second]), ['access-2', 'access-2']);
      expect(server.requestsTo(_refreshPath), hasLength(1));
    });

    test(
      'on refresh-conflict rereads and uses what the other isolate saved',
      () async {
        await store.write(sessionWith(accessValidFor: Duration.zero));
        server.handlers['POST $_refreshPath'] = (_) async {
          await store.write(
            sessionWith(accessToken: 'access-other', refreshToken: 'refresh-2'),
          );
          return FakeReply.problem(409, 'refresh-conflict');
        };

        expect(await refresher().validAccessToken(), 'access-other');
        expect(server.requestsTo(_refreshPath), hasLength(1));
        expect(ended, isEmpty);
      },
    );

    test('two isolates renewing at once end with one shared session', () async {
      await store.write(sessionWith(accessValidFor: Duration.zero));
      final firstArrived = Completer<void>();
      final release = Completer<void>();
      var calls = 0;
      server.handlers['POST $_refreshPath'] = (request) async {
        calls++;
        if (calls == 1) {
          firstArrived.complete();
          await release.future;
          return FakeReply(
            200,
            sessionJson(accessToken: 'access-2', refreshToken: 'refresh-2'),
          );
        }
        return FakeReply.problem(409, 'refresh-conflict');
      };
      final ui = refresher();
      final service = refresher(
        sleep: (_) => Future<void>.delayed(const Duration(milliseconds: 100)),
      );

      final fromUi = ui.validAccessToken();
      await firstArrived.future;
      final fromService = service.validAccessToken();
      await Future<void>.delayed(const Duration(milliseconds: 50));
      release.complete();

      expect(await fromUi, 'access-2');
      expect(await fromService, 'access-2');
      expect((await store.read())?.refreshToken, 'refresh-2');
      expect(ended, isEmpty);
    });

    test('gives up after the conflict retries and keeps the session', () async {
      await store.write(sessionWith(accessValidFor: Duration.zero));
      server.handlers['POST $_refreshPath'] = (_) =>
          FakeReply.problem(409, 'refresh-conflict');

      await expectLater(
        refresher(maxConflictRetries: 2).validAccessToken(),
        throwsA(isA<TokenRefreshUnavailableException>()),
      );
      expect(server.requestsTo(_refreshPath), hasLength(3));
      expect(await store.read(), isNotNull);
    });

    for (final (type, reason) in [
      ('invalid-refresh-token', SessionEndReason.invalidRefreshToken),
      ('device-not-linked', SessionEndReason.deviceNotLinked),
      ('driver-suspended', SessionEndReason.driverSuspended),
      ('tenant-suspended', SessionEndReason.tenantSuspended),
    ]) {
      test('$type ends the session', () async {
        await store.write(sessionWith(accessValidFor: Duration.zero));
        server.handlers['POST $_refreshPath'] = (_) => FakeReply.problem(
          type == 'invalid-refresh-token' ? 401 : 403,
          type,
        );

        await expectLater(
          refresher().validAccessToken(),
          throwsA(
            isA<SessionEndedException>().having(
              (e) => e.reason,
              'reason',
              reason,
            ),
          ),
        );
        expect(await store.read(), isNull);
        expect(ended, [reason]);
      });
    }

    test('a network error keeps the session and the unexpired token', () async {
      await store.write(
        sessionWith(accessValidFor: const Duration(seconds: 30)),
      );
      await server.close();

      expect(await refresher().validAccessToken(), 'access-1');
      expect(await store.read(), isNotNull);
      expect(ended, isEmpty);
    });

    test(
      'a network error with an expired token fails without signing out',
      () async {
        await store.write(sessionWith(accessValidFor: Duration.zero));
        await server.close();

        await expectLater(
          refresher().validAccessToken(),
          throwsA(isA<TokenRefreshUnavailableException>()),
        );
        expect(await store.read(), isNotNull);
        expect(ended, isEmpty);
      },
    );

    test('a server error keeps the session', () async {
      await store.write(sessionWith(accessValidFor: Duration.zero));
      server.handlers['POST $_refreshPath'] = (_) =>
          FakeReply.problem(503, 'unavailable');

      await expectLater(
        refresher().validAccessToken(),
        throwsA(isA<TokenRefreshUnavailableException>()),
      );
      expect(await store.read(), isNotNull);
    });

    test('without a stored session it reports a signed out session', () async {
      await expectLater(
        refresher().validAccessToken(),
        throwsA(
          isA<SessionEndedException>().having(
            (e) => e.reason,
            'reason',
            SessionEndReason.signedOut,
          ),
        ),
      );
    });
  });

  group('session end notification', () {
    test('a missing session is reported once as signed out', () async {
      final subject = refresher();

      for (var i = 0; i < 2; i++) {
        await expectLater(
          subject.validAccessToken(),
          throwsA(isA<SessionEndedException>()),
        );
      }

      expect(ended, [SessionEndReason.signedOut]);
    });

    test(
      'reports again after a new session was used and then removed',
      () async {
        final subject = refresher();
        await expectLater(subject.validAccessToken(), throwsA(anything));
        await store.write(sessionWith());
        await subject.validAccessToken();
        await store.clear();
        await expectLater(subject.validAccessToken(), throwsA(anything));

        expect(ended, [SessionEndReason.signedOut, SessionEndReason.signedOut]);
      },
    );
  });

  group('saving the renewed session', () {
    test(
      'keeps the session another isolate saved during the refresh',
      () async {
        await store.write(sessionWith(accessValidFor: Duration.zero));
        server.handlers['POST $_refreshPath'] = (_) async {
          await store.write(
            sessionWith(
              accessToken: 'access-other',
              refreshToken: 'refresh-other',
            ),
          );
          return FakeReply(
            200,
            sessionJson(
              accessToken: 'access-mine',
              refreshToken: 'refresh-mine',
            ),
          );
        };

        expect(await refresher().validAccessToken(), 'access-other');
        expect((await store.read())?.refreshToken, 'refresh-other');
      },
    );
  });

  group('accessTokenAfterUnauthorized', () {
    test('renews even when the rejected token has not expired', () async {
      await store.write(sessionWith());
      refreshSucceedsWith('access-2', 'refresh-2');

      expect(
        await refresher().accessTokenAfterUnauthorized('access-1'),
        'access-2',
      );
      expect(server.requestsTo(_refreshPath), hasLength(1));
    });

    test('reuses a newer token already saved by the other isolate', () async {
      await store.write(sessionWith(accessToken: 'access-2'));

      expect(
        await refresher().accessTokenAfterUnauthorized('access-1'),
        'access-2',
      );
      expect(server.requests, isEmpty);
    });
  });
}
