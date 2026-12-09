import 'package:sqlite3/sqlite3.dart';

typedef Migration = void Function(Database db);

final class LocalDb {
  LocalDb._(this.db);

  factory LocalDb.open(String path) => LocalDb.wrap(sqlite3.open(path));

  factory LocalDb.inMemory() => LocalDb.wrap(sqlite3.openInMemory());

  factory LocalDb.wrap(Database db, {List<Migration>? migrations}) {
    _configure(db);
    _migrate(db, migrations ?? LocalDb.migrations);
    return LocalDb._(db);
  }

  static const String fileName = 'mibus_chofer.db';

  static final List<Migration> migrations = [
    (db) => db.execute(
      'CREATE TABLE kv(key TEXT PRIMARY KEY, value TEXT NOT NULL)',
    ),
    (db) {
      db.execute('''
        CREATE TABLE positions_queue(
          id INTEGER PRIMARY KEY AUTOINCREMENT,
          driver_id TEXT NOT NULL,
          session_id TEXT NOT NULL,
          seq INTEGER NOT NULL,
          lat REAL NOT NULL,
          lng REAL NOT NULL,
          accuracy_m REAL NOT NULL,
          speed_kmh REAL,
          heading REAL,
          recorded_at_ms INTEGER NOT NULL,
          UNIQUE(session_id, seq))''');
      db.execute(
        'CREATE INDEX positions_queue_driver ON positions_queue(driver_id, id)',
      );
    },
  ];

  final Database db;

  int get schemaVersion => db.userVersion;

  void close() => db.close();

  static void _configure(Database db) {
    db.execute('PRAGMA busy_timeout=3000');
    db.execute('PRAGMA journal_mode=WAL');
    db.execute('PRAGMA synchronous=NORMAL');
  }

  static void _migrate(Database db, List<Migration> migrations) {
    while (true) {
      db.execute('BEGIN IMMEDIATE');
      try {
        final current = db.userVersion;
        if (current > migrations.length) {
          throw StateError(
            'La base local tiene la versión $current y la app solo conoce '
            '${migrations.length}',
          );
        }
        if (current == migrations.length) {
          db.execute('COMMIT');
          return;
        }
        migrations[current](db);
        db.userVersion = current + 1;
        db.execute('COMMIT');
      } on Object {
        db.execute('ROLLBACK');
        rethrow;
      }
    }
  }
}

final class KeyValueStore {
  KeyValueStore(this._db);

  final LocalDb _db;

  String? read(String key) {
    final rows = _db.db.select('SELECT value FROM kv WHERE key = ?', [key]);
    return rows.isEmpty ? null : rows.first['value'] as String;
  }

  void write(String key, String value) => _db.db.execute(
    'INSERT INTO kv(key, value) VALUES(?, ?) '
    'ON CONFLICT(key) DO UPDATE SET value = excluded.value',
    [key, value],
  );

  void remove(String key) =>
      _db.db.execute('DELETE FROM kv WHERE key = ?', [key]);
}
