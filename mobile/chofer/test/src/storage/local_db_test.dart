import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/device/device_identity.dart';
import 'package:mibus_chofer/src/storage/local_db.dart';
import 'package:sqlite3/sqlite3.dart';

void main() {
  late Directory temp;

  setUp(() => temp = Directory.systemTemp.createTempSync('mibus_db_'));
  tearDown(() => temp.deleteSync(recursive: true));

  String dbPath() => temp.uri.resolve(LocalDb.fileName).toFilePath();

  group('LocalDb', () {
    test('applies every migration and records the schema version', () {
      final db = LocalDb.open(dbPath());
      addTearDown(db.close);

      expect(db.schemaVersion, LocalDb.migrations.length);
    });

    test('uses WAL, NORMAL synchronous mode and a busy timeout', () {
      final db = LocalDb.open(dbPath());
      addTearDown(db.close);

      expect(db.db.select('PRAGMA journal_mode').first.values.first, 'wal');
      expect(db.db.select('PRAGMA synchronous').first.values.first, 1);
      expect(db.db.select('PRAGMA busy_timeout').first.values.first, 3000);
    });

    test('runs only the migrations that are missing', () {
      final raw = sqlite3.open(dbPath());
      final calls = <int>[];
      LocalDb.wrap(raw, migrations: [(_) => calls.add(1)]);
      LocalDb.wrap(raw, migrations: [(_) => calls.add(1), (_) => calls.add(2)]);
      raw.close();

      expect(calls, [1, 2]);
    });

    test('rolls back a failing migration and keeps the previous version', () {
      final raw = sqlite3.open(dbPath());
      addTearDown(raw.close);

      expect(
        () => LocalDb.wrap(
          raw,
          migrations: [
            (db) => db.execute('CREATE TABLE a(x INTEGER)'),
            (db) => throw StateError('falla'),
          ],
        ),
        throwsStateError,
      );
      expect(raw.userVersion, 1);
    });

    test('a second connection does not repeat migrations already applied', () {
      final first = LocalDb.open(dbPath());
      addTearDown(first.close);
      final second = LocalDb.open(dbPath());
      addTearDown(second.close);

      expect(second.schemaVersion, LocalDb.migrations.length);
      KeyValueStore(first).write('k', 'v');
      expect(KeyValueStore(second).read('k'), 'v');
    });

    test('refuses a database written by a newer version of the app', () {
      final raw = sqlite3.open(dbPath());
      addTearDown(raw.close);
      raw.userVersion = 99;

      expect(() => LocalDb.wrap(raw), throwsStateError);
    });
  });

  group('KeyValueStore', () {
    test('writes, overwrites, reads and removes values', () {
      final db = LocalDb.inMemory();
      addTearDown(db.close);
      final kv = KeyValueStore(db);

      expect(kv.read('a'), isNull);
      kv.write('a', '1');
      kv.write('a', '2');
      expect(kv.read('a'), '2');
      kv.remove('a');
      expect(kv.read('a'), isNull);
    });

    test('keeps values after closing and reopening the file', () {
      final first = LocalDb.open(dbPath());
      KeyValueStore(first).write('k', 'v');
      first.close();

      final second = LocalDb.open(dbPath());
      addTearDown(second.close);
      expect(KeyValueStore(second).read('k'), 'v');
    });
  });

  group('DeviceIdentity.loadOrCreateDeviceId', () {
    test('generates the device id once and reuses it after reopening', () {
      var generated = 0;
      String generate() => 'device-${++generated}';

      final first = LocalDb.open(dbPath());
      final id = DeviceIdentity.loadOrCreateDeviceId(
        KeyValueStore(first),
        generate: generate,
      );
      first.close();
      final second = LocalDb.open(dbPath());
      addTearDown(second.close);
      final again = DeviceIdentity.loadOrCreateDeviceId(
        KeyValueStore(second),
        generate: generate,
      );

      expect(id, 'device-1');
      expect(again, 'device-1');
      expect(generated, 1);
    });
  });
}
