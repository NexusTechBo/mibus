import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/session_store.dart';

import 'fakes.dart';

void main() {
  late MemorySecureStore secure;
  late SessionStore store;

  setUp(() {
    secure = MemorySecureStore();
    store = SessionStore(secure);
  });

  test('reads back the session it wrote', () async {
    await store.write(sessionWith());

    final read = await store.read();

    expect(read?.accessToken, 'access-1');
    expect(read?.refreshToken, 'refresh-1');
    expect(
      read?.accessTokenExpiresAt,
      fixedNow.add(const Duration(minutes: 15)),
    );
    expect(read?.driverName, 'Carlos Mamani Quispe');
    expect(read?.firstName, 'Carlos');
    expect(read?.tenantName, 'Central de prueba');
  });

  test('returns null when there is no session', () async {
    expect(await store.read(), isNull);
  });

  test('deletes a corrupt session instead of failing', () async {
    secure.values[SessionStore.key] = '{"accessToken": 3';

    expect(await store.read(), isNull);
    expect(secure.values, isEmpty);
  });

  test('deletes a session with missing fields', () async {
    secure.values[SessionStore.key] = '{"accessToken": "a"}';

    expect(await store.read(), isNull);
    expect(secure.values, isEmpty);
  });

  test('a Keystore failure clears the session and asks to sign in', () async {
    await store.write(sessionWith());
    secure.readError = PlatformException(code: 'keystore');

    expect(await store.read(), isNull);
    secure.readError = null;
    expect(secure.values, isEmpty);
  });

  group('without clearing on read failure', () {
    late SessionStore serviceStore;

    setUp(() => serviceStore = SessionStore(secure, clearOnReadFailure: false));

    test('a Keystore failure is reported and keeps the session', () async {
      await store.write(sessionWith());
      secure.readError = PlatformException(code: 'keystore');

      await expectLater(
        serviceStore.read(),
        throwsA(isA<SessionUnavailableException>()),
      );
      secure.readError = null;
      expect(secure.values, isNotEmpty);
      expect((await serviceStore.read())?.accessToken, 'access-1');
    });

    test('readRetrying gives up after the attempts', () async {
      await store.write(sessionWith());
      secure.readError = PlatformException(code: 'keystore');

      await expectLater(
        serviceStore.readRetrying(attempts: 2, delay: Duration.zero),
        throwsA(isA<SessionUnavailableException>()),
      );
      secure.readError = null;
      expect(secure.values, isNotEmpty);
    });

    test(
      'readRetrying returns the session once the Keystore answers',
      () async {
        await store.write(sessionWith());
        secure.readError = PlatformException(code: 'keystore');

        final reading = serviceStore.readRetrying(
          delay: const Duration(milliseconds: 20),
        );
        await Future<void>.delayed(const Duration(milliseconds: 5));
        secure.readError = null;

        expect((await reading)?.accessToken, 'access-1');
      },
    );
  });

  test('clear removes the session', () async {
    await store.write(sessionWith());

    await store.clear();

    expect(await store.read(), isNull);
  });
}
