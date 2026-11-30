import 'dart:math';

/// Generates a random UUID version 4, such as
/// `3f2b8c1e-9a4d-4e7f-b2c6-1d0e5a7f9b3c`.
///
/// Written here instead of adding the `uuid` package: the driver only needs
/// one id per tracking session. Pass a seeded [random] in tests.
String generateSessionId([Random? random]) {
  final rng = random ?? Random.secure();
  final bytes = List<int>.generate(16, (_) => rng.nextInt(256));
  bytes[6] = (bytes[6] & 0x0f) | 0x40; // Version 4.
  bytes[8] = (bytes[8] & 0x3f) | 0x80; // RFC 4122 variant.
  final hex = [for (final byte in bytes) byte.toRadixString(16).padLeft(2, '0')]
      .join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-'
      '${hex.substring(12, 16)}-${hex.substring(16, 20)}-${hex.substring(20)}';
}
