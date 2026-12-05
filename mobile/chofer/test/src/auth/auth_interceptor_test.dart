import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/api_client.dart';
import 'package:mibus_chofer/src/auth/session_store.dart';
import 'package:mibus_chofer/src/auth/token_refresher.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import 'fakes.dart';

const _refreshPath = '/driver/auth/refresh';
const _assignmentPath = '/driver/me/assignment';

void main() {
  late FakeApiServer server;
  late SessionStore store;
  late List<SessionEndReason> ended;
  late Dio dio;
  late Dio retryDio;

  setUp(() async {
    server = await FakeApiServer.start();
    store = SessionStore(MemorySecureStore());
    ended = [];
    final refresher = TokenRefresher(
      store: store,
      refresh: refreshCallFor(
        DriverAuthClient(createPublicDio(server.baseUri)),
      ),
      deviceId: 'device-1',
      now: () => fixedNow,
      sleep: (_) async {},
      onSessionEnded: ended.add,
    );
    retryDio = createPublicDio(server.baseUri);
    dio = createAuthenticatedDio(server.baseUri, refresher, retryDio: retryDio);
  });

  tearDown(() async {
    dio.close(force: true);
    retryDio.close(force: true);
    await server.close();
  });

  void refreshSucceedsWith(String access, String refresh) {
    server.handlers['POST $_refreshPath'] = (_) =>
        FakeReply(200, sessionJson(accessToken: access, refreshToken: refresh));
  }

  Future<Object?> getAssignment() async =>
      (await guardApi(() => dio.get<Object?>(_assignmentPath))).data;

  test('sends the stored access token as Bearer', () async {
    await store.write(sessionWith());
    server.handlers['GET $_assignmentPath'] = (_) =>
        const FakeReply(200, {'ok': true});

    expect(await getAssignment(), {'ok': true});
    expect(server.requestsTo(_assignmentPath).single.bearer, 'access-1');
    expect(server.requestsTo(_refreshPath), isEmpty);
  });

  test('renews before the request when the token is about to expire', () async {
    await store.write(sessionWith(accessValidFor: const Duration(seconds: 10)));
    refreshSucceedsWith('access-2', 'refresh-2');
    server.handlers['GET $_assignmentPath'] = (_) =>
        const FakeReply(200, {'ok': true});

    await getAssignment();

    expect(server.requests.map((r) => r.path), [_refreshPath, _assignmentPath]);
    expect(server.requestsTo(_assignmentPath).single.bearer, 'access-2');
  });

  test('on 401 renews and retries the request once', () async {
    await store.write(sessionWith());
    refreshSucceedsWith('access-2', 'refresh-2');
    server.handlers['GET $_assignmentPath'] = (request) =>
        request.bearer == 'access-2'
        ? const FakeReply(200, {'ok': true})
        : FakeReply.problem(401, 'unauthorized');

    expect(await getAssignment(), {'ok': true});
    expect(
      [for (final r in server.requestsTo(_assignmentPath)) r.bearer],
      ['access-1', 'access-2'],
    );
    expect(server.requestsTo(_refreshPath), hasLength(1));
  });

  test('does not loop when the retried request is also rejected', () async {
    await store.write(sessionWith());
    refreshSucceedsWith('access-2', 'refresh-2');
    server.handlers['GET $_assignmentPath'] = (_) =>
        FakeReply.problem(401, 'unauthorized');

    await expectLater(
      getAssignment(),
      throwsA(isA<ApiProblem>().having((p) => p.status, 'status', 401)),
    );
    expect(server.requestsTo(_assignmentPath), hasLength(2));
    expect(server.requestsTo(_refreshPath), hasLength(1));
  });

  test('a rejected refresh ends the session and fails the request', () async {
    await store.write(sessionWith());
    server.handlers['POST $_refreshPath'] = (_) =>
        FakeReply.problem(401, 'invalid-refresh-token');
    server.handlers['GET $_assignmentPath'] = (_) =>
        FakeReply.problem(401, 'unauthorized');

    await expectLater(getAssignment(), throwsA(isA<SessionEndedException>()));
    expect(await store.read(), isNull);
    expect(ended, [SessionEndReason.invalidRefreshToken]);
  });

  test(
    'without a session the request fails before reaching the server',
    () async {
      await expectLater(getAssignment(), throwsA(isA<SessionEndedException>()));
      expect(server.requests, isEmpty);
    },
  );

  test('parallel requests with an expiring token share one refresh', () async {
    await store.write(sessionWith(accessValidFor: Duration.zero));
    refreshSucceedsWith('access-2', 'refresh-2');
    server.handlers['GET $_assignmentPath'] = (_) =>
        const FakeReply(200, {'ok': true});

    await Future.wait([getAssignment(), getAssignment(), getAssignment()]);

    expect(server.requestsTo(_refreshPath), hasLength(1));
    expect(server.requestsTo(_assignmentPath).map((r) => r.bearer).toSet(), {
      'access-2',
    });
  });
}
