enum Occupancy {
  empty('Empty', 'Vacío'),

  seats('Seats', 'Con asientos'),

  full('Full', 'Lleno');

  const Occupancy(this.wireName, this.label);

  final String wireName;

  final String label;

  static Occupancy fromJson(Object? value) {
    for (final occupancy in values) {
      if (occupancy.wireName == value) return occupancy;
    }
    throw FormatException('Ocupación desconocida', value);
  }

  static Occupancy? tryFromJson(Object? value) {
    for (final occupancy in values) {
      if (occupancy.wireName == value) return occupancy;
    }
    return null;
  }

  String toJson() => wireName;
}
