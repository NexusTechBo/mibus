import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:material_ui/material_ui.dart';

import 'src/permissions/permission_flow.dart';
import 'src/permissions/permission_gateway.dart';
import 'src/poc/chofer_poc_controller.dart';
import 'src/poc/poc_screen.dart';
import 'src/tracking/tracking_service.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  FlutterForegroundTask.initCommunicationPort();
  runApp(
    ChoferApp(
      controller: ChoferPocController(
        service: ForegroundTrackingService(),
        permissions: PermissionFlow(const PluginPermissionGateway()),
      ),
    ),
  );
}

class ChoferApp extends StatelessWidget {
  const ChoferApp({super.key, required this.controller});

  final ChoferPocController controller;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'MiBus Chofer',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        colorScheme: ColorScheme.fromSeed(seedColor: const Color(0xFF0E6B55)),
      ),
      home: PocScreen(controller: controller),
    );
  }
}
