Map<String, Object?> asJsonObject(Object? value, String context) {
  if (value is Map) {
    return value.map((key, item) => MapEntry(key.toString(), item));
  }
  throw FormatException('$context: se esperaba un objeto JSON', value);
}

String readString(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is String) return value;
  throw FormatException('Campo "$key": se esperaba texto', value);
}

int readInt(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is int) return value;
  if (value is double && value == value.truncateToDouble()) {
    return value.toInt();
  }
  throw FormatException('Campo "$key": se esperaba un entero', value);
}

double readDouble(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is num) return value.toDouble();
  throw FormatException('Campo "$key": se esperaba un número', value);
}

double? readOptionalDouble(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value == null) return null;
  if (value is num) return value.toDouble();
  throw FormatException('Campo "$key": se esperaba un número', value);
}

DateTime readUtcDateTime(Map<String, Object?> json, String key) {
  final text = readString(json, key);
  final parsed = DateTime.tryParse(text);
  if (parsed == null) {
    throw FormatException('Campo "$key": fecha ISO-8601 inválida', text);
  }
  return parsed.toUtc();
}

String writeUtcDateTime(DateTime value) => value.toUtc().toIso8601String();

String? readOptionalString(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value == null) return null;
  if (value is String) return value;
  throw FormatException('Campo "$key": se esperaba texto', value);
}

int? readOptionalInt(Map<String, Object?> json, String key) {
  if (json[key] == null) return null;
  return readInt(json, key);
}
