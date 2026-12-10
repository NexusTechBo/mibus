import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart';
import 'package:mibus_core/mibus_core.dart' hide Direction;

import '../app/widgets.dart';
import '../shift/shift_format.dart';
import 'history_providers.dart';

const Color _softOnPrimary = Color(0xFFCFE8DF);

class HistoryScreen extends ConsumerWidget {
  const HistoryScreen({super.key});

  Future<void> _refresh(WidgetRef ref) async {
    ref
      ..invalidate(todayHistoryProvider)
      ..invalidate(weekHistoryProvider);
    await ref.read(pastShiftsControllerProvider.notifier).refresh();
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final past = ref.watch(pastShiftsControllerProvider);
    final pastController = ref.read(pastShiftsControllerProvider.notifier);
    return Scaffold(
      body: SafeArea(
        child: RefreshIndicator(
          onRefresh: () => _refresh(ref),
          child: NotificationListener<ScrollNotification>(
            onNotification: (notification) {
              if (notification.metrics.extentAfter < 300 &&
                  ref.read(pastShiftsControllerProvider).error == null) {
                unawaited(pastController.loadMore());
              }
              return false;
            },
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.fromLTRB(16, 20, 16, 24),
              children: [
                ScreenHeader(title: 'Mis turnos', onBack: () => context.pop()),
                const SizedBox(height: 14),
                _TodayCard(today: ref.watch(todayHistoryProvider)),
                const SizedBox(height: 14),
                _WeekCard(week: ref.watch(weekHistoryProvider)),
                const SizedBox(height: 14),
                _PastShiftsCard(state: past, onRetry: pastController.retry),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _TodayCard extends StatelessWidget {
  const _TodayCard({required this.today});

  final AsyncValue<DriverShiftHistoryResponse> today;

  @override
  Widget build(BuildContext context) {
    final value = today.value;
    final Widget body;
    if (value != null) {
      final items = value.shifts.items;
      final subtitle = items.isEmpty
          ? 'Hoy · todavía no tienes turnos'
          : 'Hoy · Int. ${items.first.bus.internalNumber} · desde '
                '${formatLaPazHourMinute(items.last.startedAt)}';
      body = Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(
            subtitle,
            key: const ValueKey('today-subtitle'),
            style: const TextStyle(fontSize: 14, color: _softOnPrimary),
          ),
          const SizedBox(height: 14),
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Expanded(
                child: _Stat(
                  key: const ValueKey('today-trips'),
                  value: '${value.totals.trips}',
                  label: value.totals.trips == 1 ? 'vuelta' : 'vueltas',
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: _Stat(
                  key: const ValueKey('today-duration'),
                  value: formatHoursMinutes(value.totals.durationMinutes),
                  label: 'en ruta',
                ),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: _Stat(
                  key: const ValueKey('today-distance'),
                  value: formatKm(value.totals.distanceKm),
                  label: 'recorridos',
                ),
              ),
            ],
          ),
          const SizedBox(height: 12),
          const Text(
            'Los km se calculan al terminar cada vuelta.',
            style: TextStyle(fontSize: 13, color: _softOnPrimary),
          ),
        ],
      );
    } else if (today.hasError && !today.isLoading) {
      body = const Text(
        'No se pudo cargar el resumen de hoy. Desliza hacia abajo para '
        'reintentar.',
        style: TextStyle(fontSize: 16, color: Colors.white),
      );
    } else {
      body = const Center(
        child: Padding(
          padding: EdgeInsets.all(12),
          child: CircularProgressIndicator(color: Colors.white),
        ),
      );
    }
    return Container(
      key: const ValueKey('today-card'),
      padding: const EdgeInsets.all(18),
      decoration: BoxDecoration(
        color: MiBusColors.primary,
        borderRadius: BorderRadius.circular(20),
      ),
      child: body,
    );
  }
}

class _Stat extends StatelessWidget {
  const _Stat({super.key, required this.value, required this.label});

  final String value;
  final String label;

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          value,
          style: MiBusTypography.title.copyWith(
            fontSize: 26,
            color: Colors.white,
          ),
        ),
        Text(
          label,
          style: const TextStyle(fontSize: 13, color: _softOnPrimary),
        ),
      ],
    );
  }
}

class _WeekCard extends StatelessWidget {
  const _WeekCard({required this.week});

  final AsyncValue<DriverShiftHistoryResponse> week;

  @override
  Widget build(BuildContext context) {
    final value = week.value;
    final String summary;
    String? badge;
    if (value != null) {
      final duration = formatHoursMinutes(value.totals.durationMinutes);
      summary = '${tripsText(value.totals.trips)} · $duration en ruta';
      badge = shiftsText(value.totals.shifts);
    } else if (week.hasError && !week.isLoading) {
      summary = 'No se pudo cargar';
    } else {
      summary = 'Cargando…';
    }
    return SectionCard(
      key: const ValueKey('week-card'),
      padding: const EdgeInsets.all(16),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Text(
                  'Esta semana',
                  style: TextStyle(fontSize: 14, color: MiBusColors.muted),
                ),
                const SizedBox(height: 2),
                Text(
                  summary,
                  key: const ValueKey('week-summary'),
                  style: const TextStyle(
                    fontSize: 18,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ],
            ),
          ),
          if (badge != null) ...[
            const SizedBox(width: 8),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
              decoration: BoxDecoration(
                color: MiBusColors.primarySoft,
                borderRadius: BorderRadius.circular(8),
              ),
              child: Text(
                badge,
                key: const ValueKey('week-shifts'),
                style: const TextStyle(
                  fontSize: 13,
                  fontWeight: FontWeight.w600,
                  color: MiBusColors.primaryDark,
                ),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class _PastShiftsCard extends StatelessWidget {
  const _PastShiftsCard({required this.state, required this.onRetry});

  final PastShiftsState state;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    return SectionCard(
      padding: const EdgeInsets.fromLTRB(16, 6, 16, 6),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const Padding(
            padding: EdgeInsets.fromLTRB(0, 10, 0, 4),
            child: Text(
              'Turnos de este mes',
              style: TextStyle(fontSize: 15, fontWeight: FontWeight.w600),
            ),
          ),
          for (final shift in state.items) _PastShiftRow(shift: shift),
          if (state.isEmpty)
            const Padding(
              padding: EdgeInsets.symmetric(vertical: 16),
              child: Text(
                'Todavía no tienes turnos este mes.',
                key: ValueKey('past-empty'),
                style: TextStyle(fontSize: 16, color: MiBusColors.muted),
              ),
            ),
          if (state.error case final error?)
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 10),
              child: MessageBanner(
                message: error,
                tone: BannerTone.warning,
                actionLabel: 'Reintentar',
                actionKey: const ValueKey('past-retry'),
                onAction: onRetry,
              ),
            ),
          if (state.loading)
            const Padding(
              padding: EdgeInsets.all(16),
              child: Center(child: CircularProgressIndicator()),
            ),
        ],
      ),
    );
  }
}

class _PastShiftRow extends StatelessWidget {
  const _PastShiftRow({required this.shift});

  final DriverShiftSummaryResponse shift;

  @override
  Widget build(BuildContext context) {
    final start = formatLaPazHourMinute(shift.startedAt);
    final endedAt = shift.endedAt;
    final end = endedAt == null ? 'en curso' : formatLaPazHourMinute(endedAt);
    return Container(
      key: ValueKey('past-shift-${shift.id}'),
      decoration: const BoxDecoration(
        border: Border(top: BorderSide(color: MiBusColors.divider)),
      ),
      padding: const EdgeInsets.symmetric(vertical: 12),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  formatLaPazDayName(shift.startedAt),
                  style: const TextStyle(
                    fontSize: 16,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                Text(
                  'Int. ${shift.bus.internalNumber} · $start – $end',
                  style: const TextStyle(
                    fontSize: 14,
                    color: MiBusColors.muted,
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(width: 8),
          Text(
            tripsText(shift.tripCount),
            style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w600),
          ),
        ],
      ),
    );
  }
}
