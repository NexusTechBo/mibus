/// Direction of travel of a bus on its line.
enum Direction {
  /// Outbound trip ("Ida").
  outbound('Outbound', 'Ida'),

  /// Inbound trip ("Vuelta").
  inbound('Inbound', 'Vuelta');

  const Direction(this.wireName, this.label);

  /// The value used in JSON and SignalR messages.
  final String wireName;

  /// The text shown in the UI (es-BO).
  final String label;

  /// Parses a JSON value (`"Outbound"` or `"Inbound"`).
  ///
  /// Throws a [FormatException] for any other value.
  static Direction fromJson(Object? value) {
    for (final direction in values) {
      if (direction.wireName == value) return direction;
    }
    throw FormatException('Sentido desconocido', value);
  }

  /// The JSON representation of this direction.
  String toJson() => wireName;
}
