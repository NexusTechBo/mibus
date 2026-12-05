import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'src/app/chofer_app.dart';
import 'src/app/providers.dart';
import 'src/device/device_identity.dart';
import 'src/storage/local_db.dart';
import 'src/storage/local_db_file.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  FlutterForegroundTask.initCommunicationPort();
  MiBusTypography.registerLicenses();
  final db = await openLocalDbFile();
  final device = await DeviceIdentity.load(KeyValueStore(db));
  runApp(
    ProviderScope(
      overrides: [
        localDbProvider.overrideWithValue(db),
        deviceIdentityProvider.overrideWithValue(device),
      ],
      child: const ChoferApp(),
    ),
  );
}
