// Strict readers for hand-written JSON contracts.
//
// They throw [FormatException] (never `TypeError`) on missing or mistyped
// fields, so callers handling network data can catch a single `Exception`
// type.

/// Returns [value] as a JSON object or throws a [FormatException].
Map<String, Object?> asJsonObject(Object? value, String context) {
  if (value is Map) {
    return value.map((key, item) => MapEntry(key.toString(), item));
  }
  throw FormatException('$context: se esperaba un objeto JSON', value);
}

/// Reads a required string field.
String readString(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is String) return value;
  throw FormatException('Campo "$key": se esperaba texto', value);
}

/// Reads a required integer field.
int readInt(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is int) return value;
  if (value is double && value == value.truncateToDouble()) {
    return value.toInt();
  }
  throw FormatException('Campo "$key": se esperaba un entero', value);
}

/// Reads a required numeric field as a [double].
double readDouble(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value is num) return value.toDouble();
  throw FormatException('Campo "$key": se esperaba un número', value);
}

/// Reads an optional numeric field; missing and `null` both give `null`.
double? readOptionalDouble(Map<String, Object?> json, String key) {
  final value = json[key];
  if (value == null) return null;
  if (value is num) return value.toDouble();
  throw FormatException('Campo "$key": se esperaba un número', value);
}

/// Reads a required ISO-8601 timestamp and returns it in UTC.
DateTime readUtcDateTime(Map<String, Object?> json, String key) {
  final text = readString(json, key);
  final parsed = DateTime.tryParse(text);
  if (parsed == null) {
    throw FormatException('Campo "$key": fecha ISO-8601 inválida', text);
  }
  return parsed.toUtc();
}

/// Formats [value] as an ISO-8601 UTC timestamp (`...Z`).
String writeUtcDateTime(DateTime value) => value.toUtc().toIso8601String();
