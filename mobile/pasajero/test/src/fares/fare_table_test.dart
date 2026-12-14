import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/api.dart' as api;
import 'package:mibus_pasajero/src/fares/fare_table.dart';

import '../fakes.dart';

void main() {
  test('merges symmetric segments and names each one', () {
    final table = FareTableView.from(
      api.PublicFareTableResponse.fromJson(fareTableJson()),
    );

    expect(
      [for (final row in table.rows) row.label],
      [
        'Dentro de Cochabamba',
        'Cochabamba ↔ Quillacollo',
        'Dentro de Quillacollo',
      ],
    );
    expect(table.rows.first.general, 300);
    expect(table.rows.first.student, 150);
    expect(table.rows.first.senior, isNull);
    expect(table.rows[1].touches(zoneQuilla), isTrue);
    expect(table.rows.first.touches(zoneQuilla), isFalse);
  });

  test('explains the discounts and shows undefined amounts as Bs —', () {
    final table = FareTableView.from(
      api.PublicFareTableResponse.fromJson(fareTableJson()),
    );

    expect(table.discountNotes, ['Estudiante: 50 % menos que la General.']);
    expect(formatFareCents(null), 'Bs —');
    expect(formatFareCents(300), 'Bs 3,00');
  });
}
