import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import 'permission_providers.dart';

class PermissionsRefreshOnResume extends ConsumerStatefulWidget {
  const PermissionsRefreshOnResume({super.key, required this.child});

  final Widget child;

  @override
  ConsumerState<PermissionsRefreshOnResume> createState() =>
      _PermissionsRefreshOnResumeState();
}

class _PermissionsRefreshOnResumeState
    extends ConsumerState<PermissionsRefreshOnResume> {
  late final AppLifecycleListener _lifecycle;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(
      onResume: () => ref.invalidate(permissionSummaryProvider),
    );
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
