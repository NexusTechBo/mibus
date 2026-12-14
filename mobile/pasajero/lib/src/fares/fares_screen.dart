import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

import '../api/public_api.dart';
import '../app/activity.dart';
import '../app/format.dart';
import '../app/routes.dart';
import '../app/widgets.dart';
import '../favorites/favorites.dart';
import '../lines/line_detail_provider.dart';
import '../lines/line_list_tile.dart';
import '../lines/line_picker.dart';
import '../location/geo.dart';
import '../location/location_providers.dart';
import 'fare_table.dart';
import 'fares_providers.dart';
import 'frequency_estimator.dart';

const String payOnBoardText = 'El pasaje se paga al chofer al subir.';

const String cardHoldersText =
    'Estudiantes y adultos mayores muestran su carnet al chofer.';

class FaresScreen extends ConsumerStatefulWidget {
  const FaresScreen({super.key, this.lineId});

  final String? lineId;

  @override
  ConsumerState<FaresScreen> createState() => _FaresScreenState();
}

class _FaresScreenState extends ConsumerState<FaresScreen> {
  String? _requested;

  @override
  void initState() {
    super.initState();
    _rememberRequestedLine();
  }

  @override
  void didUpdateWidget(FaresScreen oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.lineId != widget.lineId) _rememberRequestedLine();
  }

  void _rememberRequestedLine() {
    final lineId = widget.lineId;
    if (lineId == null || lineId.isEmpty) return;
    _requested = lineId;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      ref.read(lastViewedLineProvider.notifier).remember(lineId);
      setState(() => _requested = null);
    });
  }

  Future<void> _changeLine() async {
    final chosen = await showLinePicker(context);
    if (chosen == null || !mounted) return;
    ref.read(lastViewedLineProvider.notifier).remember(chosen);
    context.go(AppRoutes.faresFor(chosen));
  }

  @override
  Widget build(BuildContext context) {
    final lastViewed = ref.watch(lastViewedLineProvider);
    final lineId = _requested ?? lastViewed;
    return Scaffold(
      appBar: AppBar(
        title: const Text('Tarifas'),
        actions: [
          if (lineId != null)
            TextButton(
              key: const ValueKey('change-line'),
              onPressed: _changeLine,
              child: const Text('Cambiar línea'),
            ),
        ],
      ),
      body: lineId == null
          ? _NoLine(onChoose: _changeLine)
          : _LineFares(lineId: lineId),
    );
  }
}

class _NoLine extends StatelessWidget {
  const _NoLine({required this.onChoose});

  final VoidCallback onChoose;

  @override
  Widget build(BuildContext context) {
    final textTheme = Theme.of(context).textTheme;
    return ListView(
      key: const ValueKey('fares-no-line'),
      padding: const EdgeInsets.all(16),
      children: [
        Text(
          'Elige una línea para ver sus tarifas.',
          style: textTheme.bodyLarge,
        ),
        const SizedBox(height: 12),
        FilledButton.icon(
          key: const ValueKey('choose-line'),
          onPressed: onChoose,
          icon: const Icon(Icons.search),
          label: const Text('Elegir línea'),
        ),
        const SizedBox(height: 16),
        const _PayNotice(),
      ],
    );
  }
}

class _LineFares extends ConsumerWidget {
  const _LineFares({required this.lineId});

  final String lineId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final detail = ref.watch(lineDetailProvider(lineId));
    final data = detail.value;
    final line = data?.detail;
    final current = line?.fares.current;
    final scheduled = line?.fares.scheduled;
    final origin = ref.watch(searchOriginProvider);
    final active = ref.watch(routeActiveProvider(AppRoutes.fares));
    final quote = !active || origin == null || current == null
        ? null
        : ref.watch(
            fareQuoteProvider((
              lineId: lineId,
              origin: roundPoint(origin.point, searchCoordinateDecimals),
            )),
          );
    final originZone = quote?.value?.originZone;
    final currentTable = current == null ? null : FareTableView.from(current);
    final scheduledTable = scheduled == null
        ? null
        : FareTableView.from(scheduled);

    return RefreshIndicator(
      onRefresh: () async {
        ref.invalidate(lineDetailProvider(lineId));
        ref.invalidate(lineBusesProvider(lineId));
        try {
          await ref.read(lineDetailProvider(lineId).future);
        } on Exception {
          return;
        }
      },
      child: ListView(
        key: const ValueKey('fares-list'),
        padding: const EdgeInsets.fromLTRB(16, 4, 16, 32),
        children: [
          if (line != null)
            _LineHeader(line: line, table: currentTable)
          else if (detail.hasError)
            NoticeBanner(
              key: const ValueKey('fares-error'),
              text: isNotFound(detail.error!)
                  ? 'Esta línea no está disponible.'
                  : isOffline(detail.error!)
                  ? 'Sin conexión. Desliza hacia abajo para reintentar.'
                  : 'No se pudieron cargar las tarifas. Desliza hacia abajo para reintentar.',
              tone: NoticeTone.danger,
              icon: Icons.error_outline,
            )
          else
            const Padding(
              padding: EdgeInsets.all(24),
              child: Center(child: CircularProgressIndicator()),
            ),
          if (line != null) ...[
            if (data?.offlineSince case final since?)
              _Spaced(
                NoticeBanner(
                  key: const ValueKey('fares-offline'),
                  text:
                      'Sin conexión · datos de ${formatAgo(ref.read(wallClockProvider)().toUtc().difference(since))}',
                  tone: NoticeTone.warning,
                  icon: Icons.cloud_off,
                ),
              ),
            if (currentTable == null)
              const _Spaced(
                NoticeBanner(
                  key: ValueKey('fares-none'),
                  text: 'Esta línea todavía no publicó sus tarifas.',
                  tone: NoticeTone.warning,
                ),
              )
            else ...[
              if (origin != null && quote != null && quote.hasValue)
                _Spaced(
                  NoticeBanner(
                    key: const ValueKey('fare-zone'),
                    icon: Icons.place_outlined,
                    text: _zoneText(origin, originZone),
                  ),
                ),
              FareTable(table: currentTable, highlightZoneId: originZone?.id),
              const SizedBox(height: 8),
              for (final note in currentTable.discountNotes) _Note(note),
              const _Note(cardHoldersText),
            ],
            if (scheduledTable != null) ...[
              const SizedBox(height: 16),
              NoticeBanner(
                key: const ValueKey('fares-scheduled'),
                icon: Icons.event,
                tone: NoticeTone.warning,
                text:
                    'Desde el ${formatLaPazDate(scheduledTable.effectiveFrom)}: nuevas tarifas.',
              ),
              const SizedBox(height: 10),
              FareTable(table: scheduledTable),
            ],
            const SizedBox(height: 20),
            const _SectionTitle('Servicio de la línea'),
            const SizedBox(height: 10),
            _ServiceCard(lineId: lineId),
          ],
          const SizedBox(height: 12),
          const _PayNotice(),
        ],
      ),
    );
  }

  static String _zoneText(SearchOrigin origin, api.PublicZoneResponse? zone) {
    final subject = switch (origin) {
      SearchOrigin(source: OriginSource.location) => null,
      SearchOrigin(:final label) => label ?? 'El punto elegido',
    };
    final place = zone == null
        ? 'fuera de las zonas de esta línea'
        : 'en ${zone.name}';
    final sentence = subject == null ? 'Estás $place' : '$subject está $place';
    return '$sentence. Es una sugerencia: cerca del límite entre zonas puede cambiar.';
  }
}

class _LineHeader extends StatelessWidget {
  const _LineHeader({required this.line, required this.table});

  final api.PublicLineDetailResponse line;

  final FareTableView? table;

  @override
  Widget build(BuildContext context) {
    final table = this.table;
    return Padding(
      padding: const EdgeInsets.only(bottom: 14),
      child: Row(
        children: [
          LineBadge(code: line.code, color: lineColor(line.color), size: 48),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Línea ${line.code} · ${line.name}',
                  key: const ValueKey('fares-line'),
                  style: const TextStyle(
                    fontWeight: FontWeight.w600,
                    fontSize: 16,
                  ),
                ),
                if (table != null)
                  Text(
                    'Vigente desde el ${formatLaPazDate(table.effectiveFrom)}',
                    style: const TextStyle(
                      fontSize: 14,
                      color: MiBusColors.muted,
                    ),
                  ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class FareTable extends StatelessWidget {
  const FareTable({super.key, required this.table, this.highlightZoneId});

  static const List<api.PassengerCategory> categories = [
    api.PassengerCategory.general,
    api.PassengerCategory.student,
    api.PassengerCategory.senior,
  ];

  static const double gridMinWidth = 320;

  final FareTableView table;

  final String? highlightZoneId;

  @override
  Widget build(BuildContext context) {
    final scale = MediaQuery.textScalerOf(context).scale(14) / 14;
    return LayoutBuilder(
      builder: (context, constraints) {
        final grid = constraints.maxWidth >= gridMinWidth * scale;
        return DecoratedBox(
          decoration: BoxDecoration(
            color: MiBusColors.surface,
            border: Border.all(color: MiBusColors.border),
            borderRadius: BorderRadius.circular(16),
          ),
          child: ClipRRect(
            borderRadius: BorderRadius.circular(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                if (grid) _gridHeader(),
                for (final (index, row) in table.rows.indexed)
                  _row(row, grid: grid, first: index == 0 && !grid),
              ],
            ),
          ),
        );
      },
    );
  }

  Widget _gridHeader() => ExcludeSemantics(
    child: Container(
      color: MiBusColors.primarySoft,
      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
      child: const Row(
        children: [
          Expanded(flex: 16, child: _HeaderText('Tramo')),
          Expanded(flex: 10, child: _HeaderText('General', end: true)),
          Expanded(flex: 10, child: _HeaderText('Estud.', end: true)),
          Expanded(flex: 10, child: _HeaderText('Adulto m.', end: true)),
        ],
      ),
    ),
  );

  Widget _row(FareRow row, {required bool grid, required bool first}) {
    final highlighted =
        highlightZoneId != null && row.touches(highlightZoneId!);
    final semantics = [
      row.label,
      for (final category in categories)
        '${passengerCategoryLabel(category)} '
            '${row.amountFor(category) == null ? 'por definir' : formatBs(row.amountFor(category)!)}',
    ].join(', ');
    final content = grid
        ? Row(
            children: [
              Expanded(
                flex: 16,
                child: Text(
                  row.label,
                  style: const TextStyle(
                    fontWeight: FontWeight.w500,
                    fontSize: 14,
                  ),
                ),
              ),
              for (final category in categories)
                Expanded(
                  flex: 10,
                  child: _Amount(
                    row.amountFor(category),
                    general: category == api.PassengerCategory.general,
                  ),
                ),
            ],
          )
        : Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Text(
                row.label,
                style: const TextStyle(
                  fontWeight: FontWeight.w600,
                  fontSize: 14,
                ),
              ),
              const SizedBox(height: 6),
              for (final category in categories)
                Padding(
                  padding: const EdgeInsets.only(top: 2),
                  child: Row(
                    children: [
                      Expanded(
                        child: Text(
                          passengerCategoryLabel(category),
                          style: const TextStyle(
                            fontSize: 14,
                            color: MiBusColors.label,
                          ),
                        ),
                      ),
                      _Amount(
                        row.amountFor(category),
                        general: category == api.PassengerCategory.general,
                      ),
                    ],
                  ),
                ),
            ],
          );
    return Semantics(
      label: highlighted ? '$semantics, tu zona' : semantics,
      excludeSemantics: true,
      child: Container(
        key: ValueKey('fare-row-${row.originZoneId}-${row.destinationZoneId}'),
        decoration: BoxDecoration(
          color: highlighted ? MiBusColors.primarySoft : null,
          border: first
              ? null
              : const Border(top: BorderSide(color: MiBusColors.divider)),
        ),
        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
        child: content,
      ),
    );
  }
}

class _HeaderText extends StatelessWidget {
  const _HeaderText(this.text, {this.end = false});

  final String text;

  final bool end;

  @override
  Widget build(BuildContext context) => Text(
    text,
    textAlign: end ? TextAlign.end : TextAlign.start,
    style: const TextStyle(
      fontSize: 12,
      fontWeight: FontWeight.w600,
      color: MiBusColors.label,
    ),
  );
}

class _Amount extends StatelessWidget {
  const _Amount(this.cents, {required this.general});

  final int? cents;

  final bool general;

  @override
  Widget build(BuildContext context) => Text(
    formatFareCents(cents),
    textAlign: TextAlign.end,
    style: TextStyle(
      fontSize: 14,
      fontWeight: general ? FontWeight.w700 : FontWeight.w500,
      color: cents == null || !general ? MiBusColors.muted : MiBusColors.ink,
    ),
  );
}

class _ServiceCard extends ConsumerWidget {
  const _ServiceCard({required this.lineId});

  final String lineId;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final buses = ref.watch(lineBusesProvider(lineId));
    final value = buses.value;
    final String inService;
    final String frequency;
    if (value == null) {
      inService = buses.hasError ? '—' : '…';
      frequency = buses.hasError ? '—' : '…';
    } else if (value.unavailable) {
      inService = '—';
      frequency = '—';
    } else {
      inService = '${value.buses.length}';
      frequency = formatFrequency(
        ref
            .read(frequencyEstimatorProvider)
            .estimate(frequencySamples(value.buses)),
      );
    }
    return DecoratedBox(
      decoration: BoxDecoration(
        color: MiBusColors.surface,
        border: Border.all(color: MiBusColors.border),
        borderRadius: BorderRadius.circular(16),
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 4),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            _ServiceRow(
              key: const ValueKey('service-frequency'),
              label: 'Frecuencia ahora',
              value: frequency,
            ),
            _ServiceRow(
              key: const ValueKey('service-buses'),
              label: 'Buses en ruta',
              value: inService,
              divider: true,
            ),
            if (value?.unavailable ?? false)
              const Padding(
                padding: EdgeInsets.only(bottom: 8),
                child: Text(
                  'La ubicación de los buses no está disponible por ahora.',
                  style: TextStyle(fontSize: 13, color: MiBusColors.muted),
                ),
              ),
            const Divider(height: 1, color: MiBusColors.divider),
            InkWell(
              key: const ValueKey('open-line-detail'),
              onTap: () {
                final detail = ref.read(lineDetailProvider(lineId)).value;
                final line = detail?.detail;
                final direction =
                    (line == null ? null : firstPublishedDirection(line)) ??
                    Direction.outbound;
                unawaited(
                  context.push(AppRoutes.lineDetail(lineId, direction)),
                );
              },
              child: ConstrainedBox(
                constraints: const BoxConstraints(minHeight: 48),
                child: Row(
                  children: [
                    Expanded(
                      child: Text(
                        'Ver recorrido y buses en vivo',
                        style: TextStyle(
                          fontSize: 14,
                          fontWeight: FontWeight.w600,
                          color: MiBusColors.primary,
                        ),
                      ),
                    ),
                    Icon(Icons.chevron_right, color: MiBusColors.primary),
                  ],
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _ServiceRow extends StatelessWidget {
  const _ServiceRow({
    super.key,
    required this.label,
    required this.value,
    this.divider = false,
  });

  final String label;

  final String value;

  final bool divider;

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        border: divider
            ? const Border(top: BorderSide(color: MiBusColors.divider))
            : null,
      ),
      padding: const EdgeInsets.symmetric(vertical: 12),
      child: MergeSemantics(
        child: Wrap(
          alignment: WrapAlignment.spaceBetween,
          spacing: 12,
          children: [
            Text(
              label,
              style: const TextStyle(fontSize: 14, color: MiBusColors.label),
            ),
            Text(
              value,
              style: const TextStyle(fontSize: 14, fontWeight: FontWeight.w600),
            ),
          ],
        ),
      ),
    );
  }
}

class _PayNotice extends StatelessWidget {
  const _PayNotice();

  @override
  Widget build(BuildContext context) => const NoticeBanner(
    key: ValueKey('pay-on-board'),
    text: payOnBoardText,
    icon: Icons.payments_outlined,
  );
}

class _Note extends StatelessWidget {
  const _Note(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.fromLTRB(4, 0, 4, 6),
    child: Text(
      text,
      style: const TextStyle(fontSize: 13, color: MiBusColors.muted),
    ),
  );
}

class _SectionTitle extends StatelessWidget {
  const _SectionTitle(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Semantics(
    header: true,
    child: Text(
      text,
      style: TextStyle(
        fontFamily: MiBusTypography.titleFontFamily,
        fontWeight: FontWeight.w700,
        fontSize: 18,
        color: MiBusColors.ink,
      ),
    ),
  );
}

class _Spaced extends StatelessWidget {
  const _Spaced(this.child);

  final Widget child;

  @override
  Widget build(BuildContext context) =>
      Padding(padding: const EdgeInsets.only(bottom: 10), child: child);
}
