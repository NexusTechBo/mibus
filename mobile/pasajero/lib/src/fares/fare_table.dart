import 'package:mibus_core/api.dart' as api;
import 'package:mibus_core/mibus_core.dart';

String passengerCategoryLabel(api.PassengerCategory category) =>
    switch (category) {
      api.PassengerCategory.general => 'General',
      api.PassengerCategory.student => 'Estudiante',
      api.PassengerCategory.senior => 'Adulto mayor',
    };

String formatFareCents(int? cents) => cents == null ? 'Bs —' : formatBs(cents);

final class FareRow {
  const FareRow({
    required this.originZoneId,
    required this.destinationZoneId,
    required this.label,
    required this.general,
    required this.student,
    required this.senior,
  });

  final String originZoneId;

  final String destinationZoneId;

  final String label;

  final int general;

  final int? student;

  final int? senior;

  bool touches(String zoneId) =>
      originZoneId == zoneId || destinationZoneId == zoneId;

  bool get withinOneZone => originZoneId == destinationZoneId;

  int? amountFor(api.PassengerCategory category) => switch (category) {
    api.PassengerCategory.general => general,
    api.PassengerCategory.student => student,
    api.PassengerCategory.senior => senior,
  };
}

final class FareTableView {
  const FareTableView({
    required this.version,
    required this.effectiveFrom,
    required this.rows,
    required this.discountNotes,
  });

  factory FareTableView.from(api.PublicFareTableResponse table) {
    final seen = <String>{};
    final rows = <FareRow>[];
    for (final segment in table.segments) {
      final a = segment.originZone;
      final b = segment.destinationZone;
      final pair = ([a.id, b.id]..sort()).join('|');
      if (!seen.add(pair)) continue;
      rows.add(
        FareRow(
          originZoneId: a.id,
          destinationZoneId: b.id,
          label: a.id == b.id ? 'Dentro de ${a.name}' : '${a.name} ↔ ${b.name}',
          general: segment.amounts.general,
          student: segment.amounts.student,
          senior: segment.amounts.senior,
        ),
      );
    }
    return FareTableView(
      version: table.version,
      effectiveFrom: table.effectiveFrom,
      rows: List.unmodifiable(rows),
      discountNotes: List.unmodifiable([
        for (final category in table.categories)
          if (category.category != api.PassengerCategory.general &&
              category.calculation == api.FareCalculation.discountPercent &&
              category.discountPercent != null)
            '${passengerCategoryLabel(category.category)}: '
                '${category.discountPercent} % menos que la General.',
      ]),
    );
  }

  final int version;

  final DateTime effectiveFrom;

  final List<FareRow> rows;

  final List<String> discountNotes;
}
