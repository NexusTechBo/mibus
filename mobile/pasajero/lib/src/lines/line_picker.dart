import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/mibus_core.dart';

import '../favorites/favorites.dart';
import '../home/line_search_provider.dart';
import 'line_list_tile.dart';
import 'line_search_widgets.dart';

Future<String?> showLinePicker(BuildContext context) =>
    showModalBottomSheet<String>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      backgroundColor: MiBusColors.background,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(24)),
      ),
      builder: (_) => const FractionallySizedBox(
        heightFactor: 0.9,
        child: LinePickerSheet(),
      ),
    );

class LinePickerSheet extends ConsumerStatefulWidget {
  const LinePickerSheet({super.key});

  @override
  ConsumerState<LinePickerSheet> createState() => _LinePickerSheetState();
}

class _LinePickerSheetState extends ConsumerState<LinePickerSheet> {
  static const LineSearchScope _scope = LineSearchScope.fares;

  final TextEditingController _query = TextEditingController();

  @override
  void dispose() {
    _query.dispose();
    super.dispose();
  }

  void _choose(String lineId) => Navigator.of(context).pop(lineId);

  @override
  Widget build(BuildContext context) {
    final search = ref.watch(scopedLineSearchProvider(_scope));
    final favorites = ref.watch(favoritesProvider).lines;
    return Column(
      key: const ValueKey('line-picker'),
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(20, 16, 8, 8),
          child: Row(
            children: [
              Expanded(
                child: Text(
                  'Elegir línea',
                  style: TextStyle(
                    fontFamily: MiBusTypography.titleFontFamily,
                    fontWeight: FontWeight.w700,
                    fontSize: 20,
                  ),
                ),
              ),
              IconButton(
                tooltip: 'Cerrar',
                onPressed: () => Navigator.of(context).pop(),
                icon: const Icon(Icons.close),
              ),
            ],
          ),
        ),
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16),
          child: LineSearchField(
            key: const ValueKey('line-picker-search'),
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
                  showFavoriteButtons: false,
                  onOpen: (line) => _choose(line.id),
                )
              : ListView(
                  padding: const EdgeInsets.fromLTRB(16, 12, 16, 24),
                  children: [
                    if (favorites.isEmpty)
                      const Text(lineSearchIdleText)
                    else ...[
                      const Padding(
                        padding: EdgeInsets.only(bottom: 10),
                        child: Text(
                          'Favoritas',
                          style: TextStyle(fontWeight: FontWeight.w600),
                        ),
                      ),
                      for (final line in favorites)
                        Padding(
                          padding: const EdgeInsets.only(bottom: 10),
                          child: LineListTile(
                            key: ValueKey('picker-favorite-${line.id}'),
                            code: line.code,
                            name: line.name,
                            color: line.color,
                            onTap: () => _choose(line.id),
                          ),
                        ),
                    ],
                  ],
                ),
        ),
      ],
    );
  }
}
