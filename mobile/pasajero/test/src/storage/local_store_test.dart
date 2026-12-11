import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_pasajero/src/storage/local_store.dart';

void main() {
  late Directory root;
  late Directory directory;
  late FileLocalStore store;

  File fileFor(String key) =>
      File('${directory.path}${Platform.pathSeparator}$key.json');

  setUp(() async {
    root = await Directory.systemTemp.createTemp('mibus_store_');
    directory = Directory('${root.path}${Platform.pathSeparator}mibus');
    store = FileLocalStore(() async => directory);
  });

  tearDown(() async {
    if (await root.exists()) await root.delete(recursive: true);
  });

  test('creates the directory and reads back what it wrote', () async {
    await store.write('last-arrivals', {
      'lat': -17.392,
      'lines': [1, 2],
    });

    expect(await directory.exists(), isTrue);
    expect(await store.read('last-arrivals'), {
      'lat': -17.392,
      'lines': [1, 2],
    });
    expect(await store.read('missing'), isNull);
  });

  test(
    'writes through a temporary file and leaves no temporary behind',
    () async {
      await store.write('line-detail-105', {'v': 1});
      await store.write('line-detail-105', {'v': 2});

      expect(await store.read('line-detail-105'), {'v': 2});
      final names = [
        for (final entity in directory.listSync()) entity.uri.pathSegments.last,
      ];
      expect(names, ['line-detail-105.json']);
    },
  );

  test('keeps the previous value when a write was interrupted', () async {
    await store.write('line-detail-105', {'v': 1});
    await File('${fileFor('line-detail-105').path}.tmp').writeAsString('{"v":');

    final fresh = FileLocalStore(() async => directory);
    expect(await fresh.read('line-detail-105'), {'v': 1});

    await fresh.write('line-detail-105', {'v': 2});
    expect(await fresh.read('line-detail-105'), {'v': 2});
    expect(
      await File('${fileFor('line-detail-105').path}.tmp').exists(),
      isFalse,
    );
  });

  test('tolerates a corrupt file: returns null and deletes it', () async {
    await directory.create(recursive: true);
    await fileFor('last-arrivals').writeAsString('{"lat": -17.39, "lng"');

    expect(await store.read('last-arrivals'), isNull);
    expect(await fileFor('last-arrivals').exists(), isFalse);

    await store.write('last-arrivals', {'ok': true});
    expect(await store.read('last-arrivals'), {'ok': true});
  });

  test('serializes writes to the same key so the last one wins', () async {
    await Future.wait([
      for (var i = 0; i < 20; i++) store.write('line-details', {'n': i}),
    ]);

    expect(await store.read('line-details'), {'n': 19});
  });

  test('a read waits for the pending write of the same key', () async {
    final write = store.write('location-asked', true);
    final read = store.read('location-asked');

    await write;
    expect(await read, isTrue);
  });

  test('deletes a key and ignores a missing one', () async {
    await store.write('location-asked', true);
    await store.delete('location-asked');
    await store.delete('never-written');

    expect(await store.read('location-asked'), isNull);
    expect(await fileFor('location-asked').exists(), isFalse);
  });

  test('rejects keys that could escape the directory', () async {
    expect(() => store.read('../secret'), throwsArgumentError);
    expect(() => store.write('a/b', 1), throwsArgumentError);
    expect(() => store.delete(''), throwsArgumentError);
  });
}
