enum Direction {
  outbound('Outbound', 'Ida'),

  inbound('Inbound', 'Vuelta');

  const Direction(this.wireName, this.label);

  final String wireName;

  final String label;

  static Direction fromJson(Object? value) {
    for (final direction in values) {
      if (direction.wireName == value) return direction;
    }
    throw FormatException('Sentido desconocido', value);
  }

  String toJson() => wireName;
}
