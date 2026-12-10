import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import 'src/app/pasajero_app.dart';
import 'src/map/maplibre_bus_map_view.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  MiBusTypography.registerLicenses();
  await configureMapTileCache();
  runApp(const ProviderScope(child: PasajeroApp()));
}
