import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'driver_session.dart';

abstract interface class SecureStore {
  Future<String?> read(String key);

  Future<void> write(String key, String value);

  Future<void> delete(String key);
}

final class FlutterSecureStore implements SecureStore {
  const FlutterSecureStore([this._storage = const FlutterSecureStorage()]);

  final FlutterSecureStorage _storage;

  @override
  Future<String?> read(String key) => _storage.read(key: key);

  @override
  Future<void> write(String key, String value) =>
      _storage.write(key: key, value: value);

  @override
  Future<void> delete(String key) => _storage.delete(key: key);
}

final class SessionStore {
  SessionStore(this._secure);

  static const String key = 'mibus.session';

  final SecureStore _secure;

  Future<DriverSession?> read() async {
    final String? raw;
    try {
      raw = await _secure.read(key);
    } on Exception {
      await _deleteQuietly();
      return null;
    }
    if (raw == null) return null;
    try {
      final decoded = jsonDecode(raw);
      if (decoded is! Map<String, Object?>) {
        throw const FormatException('La sesión guardada no es un objeto');
      }
      return DriverSession.fromJson(decoded);
    } on FormatException {
      await _deleteQuietly();
      return null;
    }
  }

  Future<void> write(DriverSession session) =>
      _secure.write(key, jsonEncode(session.toJson()));

  Future<void> clear() => _deleteQuietly();

  Future<void> _deleteQuietly() async {
    try {
      await _secure.delete(key);
    } on Exception catch (_) {}
  }
}
