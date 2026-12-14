import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../api/public_api.dart';
import '../app/format.dart';
import '../app/routes.dart';
import '../favorites/favorites.dart';
import '../home/arrivals_provider.dart';
import '../home/line_search_provider.dart';
import '../location/geo.dart';
import '../location/location_providers.dart';
import 'line_list_tile.dart';
import 'line_search_widgets.dart';

class LinesScreen extends ConsumerStatefulWidget {
  const LinesScreen({super.key});

  @override
  ConsumerState<LinesScreen> createState() => _LinesScreenState();
}

class _LinesScreenState extends ConsumerState<LinesScreen> {
  static const LineSearchScope _scope = LineSearchScope.lines;

  final TextEditingController _query = TextEditingController();

  @override
  void dispose() {
    _query.dispose();
    super.dispose();
  }

  void _open(String lineId, Direction direction) {
    FocusScope.of(context).unfocus();
    unawaited(context.push(AppRoutes.lineDetail(lineId, direction)));
  }

  @override
  Widget build(BuildContext context) {
    final search = ref.watch(scopedLineSearchProvider(_scope));
    return Scaffold(
      appBar: AppBar(title: const Text('Líneas')),
      body: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 4, 16, 8),
            child: LineSearchField(
              key: const ValueKey('lines-search'),
              controller: _query,
              onChanged: ref
                  .read(scopedLineSearchProvider(_scope).notifier)
                  .setQuery,
              onClear: () {
                _query.clear();
                ref.read(scopedLineSearchProvider(_scope).notifier).clear();
              },
            ),
          ),
          Expanded(
            child: search.active
                ? LineSearchResultList(
                    state: search,
                    onOpen: (line) => _open(line.id, firstDirection(line)),
                  )
                : _Sections(onOpen: _open),
          ),
        ],
      ),
    );
  }
}

class _Sections extends ConsumerWidget {
  const _Sections({required this.onOpen});

  final void Function(String lineId, Direction direction) onOpen;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final favorites = ref.watch(favoritesProvider).lines;
    final origin = ref.watch(arrivalsOriginProvider);
    final key = origin == null
        ? null
        : roundPoint(origin.point, nearbyCoordinateDecimals);
    final arrivals = key == null ? null : ref.watch(arrivalsProvider(key));
    final data = arrivals?.value;
    return ListView(
      key: const ValueKey('lines-sections'),
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
      children: [
        const _SectionHeader('Favoritas'),
        if (favorites.isEmpty)
          const _Hint(
            key: ValueKey('no-favorites'),
            text: 'Toca la estrella de una línea para tenerla siempre a mano.',
          )
        else
          for (final line in favorites)
            _Spaced(
              LineListTile(
                key: ValueKey('favorite-line-${line.id}'),
                code: line.code,
                name: line.name,
                color: line.color,
                trailing: FavoriteLineButton(line: line),
                onTap: () => onOpen(line.id, line.openDirection),
              ),
            ),
        const SizedBox(height: 12),
        _SectionHeader(
          'Cerca de ti',
          trailing: switch (origin) {
            null => null,
            SearchOrigin(source: OriginSource.location) => 'Tu ubicación',
            SearchOrigin(:final label) => label ?? 'Punto elegido',
          },
        ),
        if (origin == null)
          const _Hint(
            key: ValueKey('lines-no-origin'),
            text: 'Activa tu ubicación o elige un punto en el mapa para ver las líneas cercanas.',
          )
        else if (data == null && (arrivals?.hasError ?? false))
          _Hint(
            key: const ValueKey('lines-nearby-error'),
            text: isOffline(arrivals!.error!)
                ? 'Sin conexión. Busca una línea por su nombre.'
                : 'No se pudieron cargar las líneas cercanas.',
          )
        else if (data == null)
          const Padding(
            padding: EdgeInsets.all(16),
            child: Center(child: CircularProgressIndicator()),
          )
        else if (data.response.lines.isEmpty)
          const _Hint(text: 'No hay líneas a menos de 800 m.')
        else
          for (final line in data.response.lines)
            if (bestDirection(line) case final direction?)
              _Spaced(
                LineListTile(
                  key: ValueKey('nearby-line-${line.lineId}'),
                  code: line.code,
                  name: line.name,
                  color: line.color,
                  subtitle: [
                    formatDistanceAway(direction.distanceToRouteM),
                    if (direction.toName case final name?) 'hacia $name',
                  ].join(' · '),
                  trailing: FavoriteLineButton(line: favoriteFromArrival(line)),
                  onTap: () => onOpen(
                    line.lineId,
                    Direction.fromJson(direction.direction.value),
                  ),
                ),
              ),
      ],
    );
  }
}

class _SectionHeader extends StatelessWidget {
  const _SectionHeader(this.title, {this.trailing});

  final String title;

  final String? trailing;

  @override
  Widget build(BuildContext context) {
    final trailing = this.trailing;
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: Wrap(
        alignment: WrapAlignment.spaceBetween,
        crossAxisAlignment: WrapCrossAlignment.end,
        spacing: 8,
        children: [
          Semantics(
            header: true,
            child: Text(
              title,
              style: TextStyle(
                fontFamily: MiBusTypography.titleFontFamily,
                fontWeight: FontWeight.w700,
                fontSize: 18,
                color: MiBusColors.ink,
              ),
            ),
          ),
          if (trailing != null)
            Text(
              trailing,
              style: const TextStyle(fontSize: 13, color: MiBusColors.muted),
            ),
        ],
      ),
    );
  }
}

class _Hint extends StatelessWidget {
  const _Hint({super.key, required this.text});

  final String text;

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: Text(
        text,
        style: const TextStyle(fontSize: 14, color: MiBusColors.muted),
      ),
    );
  }
}

class _Spaced extends StatelessWidget {
  const _Spaced(this.child);

  final Widget child;

  @override
  Widget build(BuildContext context) =>
      Padding(padding: const EdgeInsets.only(bottom: 10), child: child);
}
