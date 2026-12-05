import 'package:dio/dio.dart';
import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart';

import '../auth/api_client.dart';
import '../auth/auth_controller.dart';
import '../auth/auth_repository.dart';
import '../auth/session_store.dart';
import '../auth/token_refresher.dart';
import '../device/device_identity.dart';
import '../storage/local_db.dart';

final localDbProvider = Provider<LocalDb>(
  (ref) => throw UnimplementedError('localDbProvider se define en main'),
);

final deviceIdentityProvider = Provider<DeviceIdentity>(
  (ref) => throw UnimplementedError('deviceIdentityProvider se define en main'),
);

final keyValueStoreProvider = Provider<KeyValueStore>(
  (ref) => KeyValueStore(ref.watch(localDbProvider)),
);

final secureStoreProvider = Provider<SecureStore>(
  (ref) => const FlutterSecureStore(),
);

final sessionStoreProvider = Provider<SessionStore>(
  (ref) => SessionStore(ref.watch(secureStoreProvider)),
);

final apiBaseUriProvider = Provider<Uri>((ref) => mibusApiBaseUri);

final publicDioProvider = Provider<Dio>((ref) {
  final dio = createPublicDio(ref.watch(apiBaseUriProvider));
  ref.onDispose(dio.close);
  return dio;
});

final driverAuthClientProvider = Provider<DriverAuthClient>(
  (ref) => DriverAuthClient(ref.watch(publicDioProvider)),
);

final tokenRefresherProvider = Provider<TokenRefresher>(
  (ref) => TokenRefresher(
    store: ref.watch(sessionStoreProvider),
    refresh: refreshCallFor(ref.watch(driverAuthClientProvider)),
    deviceId: ref.watch(deviceIdentityProvider).deviceId,
    onSessionEnded: (reason) =>
        ref.read(authControllerProvider.notifier).sessionEnded(reason),
  ),
);

final authenticatedDioProvider = Provider<Dio>((ref) {
  final baseUri = ref.watch(apiBaseUriProvider);
  final retryDio = createPublicDio(baseUri);
  final dio = createAuthenticatedDio(
    baseUri,
    ref.watch(tokenRefresherProvider),
    retryDio: retryDio,
  );
  ref.onDispose(() {
    dio.close();
    retryDio.close();
  });
  return dio;
});

final miBusApiProvider = Provider<MiBusApi>(
  (ref) => MiBusApi(ref.watch(authenticatedDioProvider)),
);

final authRepositoryProvider = Provider<AuthRepository>(
  (ref) => AuthRepository(
    client: ref.watch(driverAuthClientProvider),
    store: ref.watch(sessionStoreProvider),
    kv: ref.watch(keyValueStoreProvider),
    device: ref.watch(deviceIdentityProvider),
  ),
);

final stopTrackingProvider = Provider<Future<void> Function()>(
  (ref) => () async {
    if (await FlutterForegroundTask.isRunningService) {
      await FlutterForegroundTask.stopService();
    }
  },
);
