import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../tracking/tracking_controller.dart';
import 'shift_controller.dart';

class ShiftLifecycle extends ConsumerStatefulWidget {
  const ShiftLifecycle({
    super.key,
    required this.child,
    this.retryInterval = const Duration(seconds: 15),
  });

  final Widget child;

  final Duration retryInterval;

  @override
  ConsumerState<ShiftLifecycle> createState() => _ShiftLifecycleState();
}

class _ShiftLifecycleState extends ConsumerState<ShiftLifecycle> {
  late final AppLifecycleListener _lifecycle;
  late final Timer _retry;
  bool _visible = true;
  bool _wasHidden = false;

  @override
  void initState() {
    super.initState();
    _lifecycle = AppLifecycleListener(
      onResume: _onResume,
      onHide: () {
        _visible = false;
        _wasHidden = true;
      },
      onShow: () => _visible = true,
    );
    _retry = Timer.periodic(widget.retryInterval, (_) {
      if (!_visible) return;
      unawaited(ref.read(shiftControllerProvider.notifier).retryPending());
    });
  }

  void _onResume() {
    _visible = true;
    if (!_wasHidden) return;
    _wasHidden = false;
    ref.read(shiftControllerProvider.notifier).onResume();
    if (ref.read(shiftControllerProvider).onShift) {
      unawaited(ref.read(trackingControllerProvider.notifier).refresh());
    }
  }

  @override
  void dispose() {
    _retry.cancel();
    _lifecycle.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => widget.child;
}
