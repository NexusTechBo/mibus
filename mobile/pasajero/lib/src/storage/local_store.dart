import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:path_provider/path_provider.dart';

abstract interface class LocalStore {
  Future<Object?> read(String key);

  Future<void> write(String key, Object? value);

  Future<void> delete(String key);
}

final class FileLocalStore implements LocalStore {
  FileLocalStore(this._directory);

  static final RegExp _validKey = RegExp(r'^[a-zA-Z0-9_.-]+$');

  final Future<Directory> Function() _directory;
  final Map<String, Future<void>> _pending = {};
  Future<Directory>? _resolved;

  @override
  Future<Object?> read(String key) async {
    await _pending[key]?.catchError((Object _) {});
    final file = await _fileFor(key);
    try {
      if (!await file.exists()) return null;
      return jsonDecode(await file.readAsString());
    } on FormatException {
      await _deleteQuietly(file);
      return null;
    } on FileSystemException {
      return null;
    }
  }

  @override
  Future<void> write(String key, Object? value) => _serialized(key, () async {
    final file = await _fileFor(key);
    final temporary = File('${file.path}.tmp');
    try {
      await temporary.writeAsString(jsonEncode(value), flush: true);
      await temporary.rename(file.path);
    } on FileSystemException {
      await _deleteQuietly(temporary);
    }
  });

  @override
  Future<void> delete(String key) => _serialized(key, () async {
    await _deleteQuietly(await _fileFor(key));
  });

  Future<void> _serialized(String key, Future<void> Function() action) {
    final previous = (_pending[key] ?? Future<void>.value()).catchError(
      (Object _) {},
    );
    final next = previous.then((_) => action());
    _pending[key] = next;
    return next.whenComplete(() {
      if (identical(_pending[key], next)) _pending.remove(key);
    });
  }

  Future<File> _fileFor(String key) async {
    if (!_validKey.hasMatch(key)) {
      throw ArgumentError.value(key, 'key', 'Clave de almacenamiento inválida');
    }
    final directory = await (_resolved ??= _createDirectory());
    return File('${directory.path}${Platform.pathSeparator}$key.json');
  }

  Future<Directory> _createDirectory() async {
    final directory = await _directory();
    await directory.create(recursive: true);
    return directory;
  }

  static Future<void> _deleteQuietly(File file) async {
    try {
      if (await file.exists()) await file.delete();
    } on FileSystemException {
      return;
    }
  }
}

final localStoreProvider = Provider<LocalStore>(
  (ref) => FileLocalStore(() async {
    final cache = await getApplicationCacheDirectory();
    return Directory('${cache.path}${Platform.pathSeparator}mibus');
  }),
);

final settingsStoreProvider = Provider<LocalStore>(
  (ref) => FileLocalStore(() async {
    final support = await getApplicationSupportDirectory();
    return Directory('${support.path}${Platform.pathSeparator}mibus');
  }),
);
