import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../realtime/realtime_providers.dart';
import 'pasajero_poc_controller.dart';
import 'poc_screen.dart';

final pocControllerProvider = Provider.autoDispose<PasajeroPocController>((
  ref,
) {
  final controller = PasajeroPocController(
    feed: ref.watch(liveFeedFactoryProvider)(),
  );
  ref.onDispose(controller.dispose);
  return controller;
});

class PocRoute extends ConsumerWidget {
  const PocRoute({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) =>
      PocScreen(controller: ref.watch(pocControllerProvider));
}
