import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../auth/auth_controller.dart';
import '../permissions/permission_flow.dart';
import '../permissions/permission_gateway.dart';
import '../tracking/tracking_service.dart';
import 'chofer_poc_controller.dart';
import 'poc_screen.dart';

class DevScreen extends ConsumerStatefulWidget {
  const DevScreen({super.key});

  @override
  ConsumerState<DevScreen> createState() => _DevScreenState();
}

class _DevScreenState extends ConsumerState<DevScreen> {
  late final ChoferPocController _controller = ChoferPocController(
    service: ForegroundTrackingService(),
    permissions: PermissionFlow(const PluginPermissionGateway()),
  );

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final auth = ref.watch(authControllerProvider);
    return PocScreen(
      controller: _controller,
      driverName: auth is SignedIn ? auth.session.driverName : '',
    );
  }
}
