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

  test('clear removes the session', () async {
    await store.write(sessionWith());

    await store.clear();

    expect(await store.read(), isNull);
  });
}
