import 'package:material_ui/material_ui.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

import '../home/line_search_provider.dart';
import 'line_list_tile.dart';

const String lineSearchIdleText =
    'Escribe al menos 2 letras: el número o nombre de la línea, o un lugar.';

String? lineSearchMessage(LineSearchState state) => switch (state.status) {
  LineSearchStatus.idle => lineSearchIdleText,
  LineSearchStatus.error =>
    state.offline
        ? 'Sin conexión. Revisa tus datos móviles e intenta de nuevo.'
        : 'No se pudo buscar. Intenta de nuevo.',
  LineSearchStatus.results when state.results.isEmpty =>
    'No encontramos líneas con ese nombre o lugar.',
  _ => null,
};

Direction firstDirection(api.PublicLineSummaryResponse line) =>
    line.directions.isEmpty
    ? Direction.outbound
    : Direction.fromJson(line.directions.first.direction.value);

class LineSearchField extends StatelessWidget {
  const LineSearchField({
    super.key,
    required this.controller,
    required this.onChanged,
    required this.onClear,
    this.hintText = 'Buscar línea o lugar',
    this.autofocus = false,
  });

  final TextEditingController controller;

  final ValueChanged<String> onChanged;

  final VoidCallback onClear;

  final String hintText;

  final bool autofocus;

  @override
  Widget build(BuildContext context) {
    final border = OutlineInputBorder(
      borderRadius: BorderRadius.circular(14),
      borderSide: const BorderSide(color: MiBusColors.border),
    );
    return TextField(
      controller: controller,
      autofocus: autofocus,
      onChanged: onChanged,
      textInputAction: TextInputAction.search,
      decoration: InputDecoration(
        hintText: hintText,
        prefixIcon: const Icon(Icons.search, color: MiBusColors.primary),
        suffixIcon: ListenableBuilder(
          listenable: controller,
          builder: (context, _) => controller.text.isEmpty
              ? const SizedBox.shrink()
              : IconButton(
                  tooltip: 'Borrar',
                  onPressed: onClear,
                  icon: const Icon(Icons.close),
                ),
        ),
        filled: true,
        fillColor: MiBusColors.surface,
        contentPadding: const EdgeInsets.symmetric(vertical: 14),
        border: border,
        enabledBorder: border,
      ),
    );
  }
}

class LineSearchResultList extends StatelessWidget {
  const LineSearchResultList({
    super.key,
    required this.state,
    required this.onOpen,
    this.showFavoriteButtons = true,
    this.padding = const EdgeInsets.fromLTRB(16, 8, 16, 24),
  });

  final LineSearchState state;

  final ValueChanged<api.PublicLineSummaryResponse> onOpen;

  final bool showFavoriteButtons;

  final EdgeInsets padding;

  @override
  Widget build(BuildContext context) {
    if (state.status == LineSearchStatus.searching && state.results.isEmpty) {
      return const Padding(
        padding: EdgeInsets.all(24),
        child: Center(child: CircularProgressIndicator()),
      );
    }
    final message = lineSearchMessage(state);
    if (message != null) {
      return ListView(
        padding: padding,
        children: [
          Text(message, style: Theme.of(context).textTheme.bodyMedium),
        ],
      );
    }
    return ListView.separated(
      key: const ValueKey('line-search-results'),
      padding: padding,
      itemCount: state.results.length,
      separatorBuilder: (_, _) => const SizedBox(height: 10),
      itemBuilder: (context, index) {
        final line = state.results[index];
        return LineListTile(
          key: ValueKey('line-result-${line.id}'),
          code: line.code,
          name: line.name,
          color: line.color,
          subtitle:
              destinationsText([
                for (final direction in line.directions) direction.toName,
              ]) ??
              line.centralName,
          trailing: showFavoriteButtons
              ? FavoriteLineButton(line: favoriteFromSummary(line))
              : null,
          onTap: () => onOpen(line),
        );
      },
    );
  }
}
