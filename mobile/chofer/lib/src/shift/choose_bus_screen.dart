import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../app/widgets.dart';
import 'bus_search_controller.dart';
import 'start_shift_screen.dart';

class ChooseBusScreen extends ConsumerStatefulWidget {
  const ChooseBusScreen({
    super.key,
    this.debounce = const Duration(milliseconds: 400),
  });

  final Duration debounce;

  @override
  ConsumerState<ChooseBusScreen> createState() => _ChooseBusScreenState();
}

class _ChooseBusScreenState extends ConsumerState<ChooseBusScreen> {
  final _query = TextEditingController();
  Timer? _debounce;

  @override
  void dispose() {
    _debounce?.cancel();
    _query.dispose();
    super.dispose();
  }

  void _onQueryChanged(String value) {
    _debounce?.cancel();
    _debounce = Timer(widget.debounce, () {
      if (mounted) {
        unawaited(ref.read(busSearchControllerProvider.notifier).search(value));
      }
    });
  }

  @override
  Widget build(BuildContext context) {
    final search = ref.watch(busSearchControllerProvider);
    final controller = ref.read(busSearchControllerProvider.notifier);
    final extra = (search.loading || search.error != null || search.isEmpty)
        ? 1
        : 0;
    return Scaffold(
      body: SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 20, 16, 0),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              ScreenHeader(title: 'Elegir bus', onBack: () => context.pop()),
              const SizedBox(height: 16),
              TextField(
                key: const ValueKey('bus-search'),
                controller: _query,
                onChanged: _onQueryChanged,
                textInputAction: TextInputAction.search,
                textCapitalization: TextCapitalization.characters,
                style: const TextStyle(fontSize: 18),
                decoration: const InputDecoration(
                  hintText: 'Buscar por interno o placa',
                  prefixIcon: Icon(Icons.search, size: 28),
                ),
              ),
              const SizedBox(height: 12),
              Expanded(
                child: NotificationListener<ScrollNotification>(
                  onNotification: (notification) {
                    if (notification.metrics.extentAfter < 300 &&
                        ref.read(busSearchControllerProvider).error == null) {
                      unawaited(controller.loadMore());
                    }
                    return false;
                  },
                  child: ListView.builder(
                    padding: const EdgeInsets.only(bottom: 24),
                    itemCount: search.items.length + extra,
                    itemBuilder: (context, index) {
                      if (index < search.items.length) {
                        final bus = search.items[index];
                        return _BusRow(bus: bus, onTap: () => context.pop(bus));
                      }
                      if (search.error case final error?) {
                        return Padding(
                          padding: const EdgeInsets.only(top: 12),
                          child: MessageBanner(
                            message: error,
                            tone: BannerTone.warning,
                            actionLabel: 'Reintentar',
                            actionKey: const ValueKey('bus-search-retry'),
                            onAction: controller.retry,
                          ),
                        );
                      }
                      if (search.isEmpty) {
                        return Padding(
                          padding: const EdgeInsets.all(24),
                          child: Text(
                            search.query.trim().isEmpty
                                ? 'La central no tiene buses activos.'
                                : 'No hay buses con «${search.query.trim()}».',
                            textAlign: TextAlign.center,
                            style: Theme.of(context).textTheme.bodyLarge,
                          ),
                        );
                      }
                      return const Padding(
                        padding: EdgeInsets.all(24),
                        child: Center(child: CircularProgressIndicator()),
                      );
                    },
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _BusRow extends StatelessWidget {
  const _BusRow({required this.bus, required this.onTap});

  final DriverBusOptionResponse bus;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 8),
      child: Material(
        color: MiBusColors.surface,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(16),
          side: const BorderSide(color: MiBusColors.border),
        ),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          key: ValueKey('bus-option-${bus.id}'),
          onTap: onTap,
          child: ConstrainedBox(
            constraints: const BoxConstraints(minHeight: 72),
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
              child: Row(
                children: [
                  const BusBadge(size: 48),
                  const SizedBox(width: 14),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Interno ${bus.internalNumber}',
                          style: const TextStyle(
                            fontSize: 19,
                            fontWeight: FontWeight.w700,
                          ),
                        ),
                        Text(
                          'Placa ${bus.plate} · Línea ${bus.lineCode}',
                          style: const TextStyle(
                            fontSize: 15,
                            color: MiBusColors.label,
                          ),
                        ),
                      ],
                    ),
                  ),
                  if (bus.inShift) ...[
                    const SizedBox(width: 8),
                    const InShiftBadge(),
                  ],
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}
