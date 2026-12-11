import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/api/line_detail_cache.dart';
import 'package:mibus_pasajero/src/storage/local_store.dart';

import '../fakes.dart';
import 'fake_http_adapter.dart';

String lineId(int n) =>
    '00000000-0000-0000-0000-${n.toString().padLeft(12, '0')}';

void main() {
  late MemoryLocalStore store;
  late DateTime now;
  late LineDetailCache cache;

  DateTime tick() => now = now.add(const Duration(seconds: 1));

  setUp(() {
    store = MemoryLocalStore();
    now = DateTime.utc(2026, 12, 10, 14);
    cache = LineDetailCache(store, now: tick);
  });

  test('stores the body and the ETag and reads them back', () async {
    await cache.put(
      line105,
      etag: '"v1"',
      body: {'id': line105, 'code': '105'},
    );

    final cached = await cache.get(line105);
    expect(cached, isNotNull);
    expect(cached!.etag, '"v1"');
    expect(cached.body, {'id': line105, 'code': '105'});
    expect(cached.savedAt, DateTime.utc(2026, 12, 10, 14, 0, 1));
    expect(store.values.keys, contains(LineDetailCache.entryKey(line105)));
  });

  test('survives a restart by reading the index and the entry', () async {
    await cache.put(
      line105,
      etag: '"v1"',
      body: {
        'id': line105,
        'routes': [
          {'direction': 'Outbound'},
        ],
      },
    );

    final restarted = LineDetailCache(store, now: tick);
    final cached = await restarted.get(line105);
    expect(cached?.etag, '"v1"');
    expect(cached?.body['routes'], [
      {'direction': 'Outbound'},
    ]);
  });

  test('keeps at most 20 lines and evicts the least recently used', () async {
    for (var i = 1; i <= 20; i++) {
      await cache.put(lineId(i), etag: '"$i"', body: {'n': i});
    }
    expect(await cache.get(lineId(1)), isNotNull);

    await cache.put(lineId(21), etag: '"21"', body: {'n': 21});

    expect(await cache.get(lineId(2)), isNull);
    expect(
      store.values.containsKey(LineDetailCache.entryKey(lineId(2))),
      isFalse,
    );
    expect(await cache.get(lineId(1)), isNotNull);
    expect(await cache.get(lineId(21)), isNotNull);
    final index = store.values[LineDetailCache.indexKey]! as Map<String, int>;
    expect(index, hasLength(20));
    expect(index.containsKey(lineId(2)), isFalse);
  });

  test('replacing a line does not count twice against the limit', () async {
    final small = LineDetailCache(store, capacity: 2, now: tick);
    await small.put(lineId(1), etag: '"a"', body: {'v': 1});
    await small.put(lineId(1), etag: '"b"', body: {'v': 2});
    await small.put(lineId(2), etag: '"c"', body: {'v': 3});

    expect((await small.get(lineId(1)))?.etag, '"b"');
    expect((await small.get(lineId(2)))?.etag, '"c"');
  });

  test('forgets an entry whose file is corrupt or missing', () async {
    await cache.put(line105, etag: '"v1"', body: {'id': line105});
    store.values[LineDetailCache.entryKey(line105)] = 'no es un objeto';

    final restarted = LineDetailCache(store, now: tick);
    expect(await restarted.get(line105), isNull);
    await pumpEventQueue();
    final index = store.values[LineDetailCache.indexKey]! as Map<String, int>;
    expect(index.containsKey(line105), isFalse);
  });

  test('ignores a corrupt index', () async {
    store.values[LineDetailCache.indexKey] = ['roto'];

    expect(await cache.get(line105), isNull);
    await cache.put(line105, etag: null, body: {'id': line105});
    expect((await cache.get(line105))?.etag, isNull);
  });

  test('ignores ids that are not safe file names', () async {
    await cache.put('../otro', etag: '"x"', body: {'id': 'x'});

    expect(await cache.get('../otro'), isNull);
    expect(store.values, isEmpty);
  });

  group('on disk', () {
    late Directory root;

    setUp(() async {
      root = await Directory.systemTemp.createTemp('mibus_cache_');
    });

    tearDown(() async {
      await deleteTempDirectory(root);
    });

    test('persists across instances and tolerates a corrupt entry', () async {
      final disk = FileLocalStore(() async => root);
      final first = LineDetailCache(disk, now: tick);
      await first.put(line105, etag: '"v1"', body: {'id': line105});
      await first.put(lineId(2), etag: '"v2"', body: {'id': lineId(2)});
      await File(
        '${root.path}${Platform.pathSeparator}'
        '${LineDetailCache.entryKey(lineId(2))}.json',
      ).writeAsString('{"etag": "v2", "body": ');

      final secondStore = FileLocalStore(() async => root);
      final second = LineDetailCache(secondStore, now: tick);
      expect((await second.get(line105))?.etag, '"v1"');
      expect(await second.get(lineId(2)), isNull);
      await secondStore.read(LineDetailCache.indexKey);
    });
  });
}
