import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

import '../app/widgets.dart';
import '../favorites/favorites.dart';

FavoriteLine favoriteFromSummary(api.PublicLineSummaryResponse line) =>
    FavoriteLine(
      id: line.id,
      code: line.code,
      name: line.name,
      color: line.color,
      direction: line.directions.isEmpty
          ? null
          : tryParseDirection(line.directions.first.direction.value),
    );

FavoriteLine favoriteFromArrival(api.PublicArrivalLineResponse line) =>
    FavoriteLine(
      id: line.lineId,
      code: line.code,
      name: line.name,
      color: line.color,
      direction: line.directions.isEmpty
          ? null
          : tryParseDirection(line.directions.first.direction.value),
    );

FavoriteLine favoriteFromDetail(api.PublicLineDetailResponse line) =>
    FavoriteLine(
      id: line.id,
      code: line.code,
      name: line.name,
      color: line.color,
      direction: firstPublishedDirection(line),
    );

Direction? firstPublishedDirection(api.PublicLineDetailResponse line) =>
    line.routes.isEmpty
    ? null
    : tryParseDirection(line.routes.first.direction.value);

String? destinationsText(Iterable<String?> destinations) {
  final names = [for (final name in destinations) ?name];
  return names.isEmpty ? null : 'Hacia ${names.join(' · ')}';
}

class LineListTile extends StatelessWidget {
  const LineListTile({
    super.key,
    required this.code,
    required this.name,
    required this.color,
    required this.onTap,
    this.subtitle,
    this.trailing,
    this.badgeSize = 48,
  });

  final String code;

  final String name;

  final String color;

  final String? subtitle;

  final Widget? trailing;

  final VoidCallback onTap;

  final double badgeSize;

  @override
  Widget build(BuildContext context) {
    final subtitle = this.subtitle;
    return Material(
      color: MiBusColors.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: const BorderSide(color: MiBusColors.border),
      ),
      child: Row(
        children: [
          Expanded(
            child: Semantics(
              button: true,
              label: ['Línea $code', name, ?subtitle].join(', '),
              onTap: onTap,
              excludeSemantics: true,
              child: InkWell(
                borderRadius: BorderRadius.circular(16),
                onTap: onTap,
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Row(
                    children: [
                      LineBadge(
                        code: code,
                        color: lineColor(color),
                        size: badgeSize,
                      ),
                      const SizedBox(width: 14),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              name,
                              style: const TextStyle(
                                fontWeight: FontWeight.w600,
                                fontSize: 15,
                              ),
                            ),
                            if (subtitle != null) ...[
                              const SizedBox(height: 4),
                              Text(
                                subtitle,
                                style: const TextStyle(
                                  fontSize: 13,
                                  color: MiBusColors.muted,
                                ),
                              ),
                            ],
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
          ?trailing,
        ],
      ),
    );
  }
}

class FavoriteLineButton extends ConsumerWidget {
  const FavoriteLineButton({
    super.key,
    required this.line,
    this.color = MiBusColors.primary,
  });

  final FavoriteLine line;

  final Color color;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final favorite = ref.watch(
      favoritesProvider.select((value) => value.isFavorite(line.id)),
    );
    return IconButton(
      key: ValueKey('favorite-${line.id}'),
      tooltip: favorite
          ? 'Quitar la línea ${line.code} de favoritas'
          : 'Agregar la línea ${line.code} a favoritas',
      isSelected: favorite,
      constraints: const BoxConstraints(minWidth: 48, minHeight: 48),
      onPressed: () => ref.read(favoritesProvider.notifier).toggleLine(line),
      icon: Icon(Icons.star_border, color: color),
      selectedIcon: Icon(Icons.star, color: color),
    );
  }
}
