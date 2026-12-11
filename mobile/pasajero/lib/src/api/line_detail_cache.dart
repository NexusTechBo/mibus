import 'dart:async';

import '../storage/local_store.dart';

final class CachedLineDetail {
  const CachedLineDetail({
    required this.lineId,
    required this.etag,
    required this.savedAt,
    required this.body,
  });

  final String lineId;

  final String? etag;

  final DateTime savedAt;

  final Map<String, Object?> body;
}

final class LineDetailCache {
  LineDetailCache(this._store, {this.capacity = 20, DateTime Function()? now})
    : _now = now ?? DateTime.now;

  static const String indexKey = 'line-details';

  static final RegExp _validId = RegExp(r'^[a-zA-Z0-9-]+$');

  final LocalStore _store;
  final DateTime Function() _now;

  final int capacity;

  final Map<String, CachedLineDetail> _memory = {};
  Map<String, int>? _index;

  static String entryKey(String lineId) => 'line-detail-$lineId';

  Future<CachedLineDetail?> get(String lineId) async {
    if (!_validId.hasMatch(lineId)) return null;
    final index = await _loadIndex();
    if (!index.containsKey(lineId)) return null;
    final cached = _memory[lineId] ?? await _readEntry(lineId);
    if (cached == null) {
      index.remove(lineId);
      unawaited(_saveIndex());
      return null;
    }
    _memory[lineId] = cached;
    index[lineId] = _now().millisecondsSinceEpoch;
    unawaited(_saveIndex());
    return cached;
  }

  Future<void> put(
    String lineId, {
    required String? etag,
    required Map<String, Object?> body,
  }) async {
    if (!_validId.hasMatch(lineId)) return;
    final now = _now();
    final entry = CachedLineDetail(
      lineId: lineId,
      etag: etag,
      savedAt: now.toUtc(),
      body: body,
    );
    _memory[lineId] = entry;
    final index = await _loadIndex();
    index[lineId] = now.millisecondsSinceEpoch;
    await _store.write(entryKey(lineId), {
      'etag': etag,
      'savedAt': entry.savedAt.toIso8601String(),
      'body': body,
    });
    final evicted = _evict(index);
    for (final id in evicted) {
      _memory.remove(id);
      await _store.delete(entryKey(id));
    }
    await _saveIndex();
  }

  List<String> _evict(Map<String, int> index) {
    if (index.length <= capacity) return const [];
    final byAge = index.entries.toList()
      ..sort((a, b) => a.value.compareTo(b.value));
    final evicted = [
      for (final entry in byAge.take(index.length - capacity)) entry.key,
    ];
    evicted.forEach(index.remove);
    return evicted;
  }

  Future<Map<String, int>> _loadIndex() async {
    final loaded = _index;
    if (loaded != null) return loaded;
    final raw = await _store.read(indexKey);
    final index = <String, int>{
      if (raw is Map)
        for (final MapEntry(:key, :value) in raw.entries)
          if (key is String && value is int) key: value,
    };
    return _index ??= index;
  }

  Future<void> _saveIndex() async {
    final index = _index;
    if (index == null) return;
    await _store.write(indexKey, Map<String, int>.of(index));
  }

  Future<CachedLineDetail?> _readEntry(String lineId) async {
    final raw = await _store.read(entryKey(lineId));
    if (raw is! Map) return null;
    final etag = raw['etag'];
    final savedAt = DateTime.tryParse(raw['savedAt']?.toString() ?? '');
    final body = raw['body'];
    if (savedAt == null || body is! Map) return null;
    return CachedLineDetail(
      lineId: lineId,
      etag: etag is String ? etag : null,
      savedAt: savedAt.toUtc(),
      body: _jsonObject(body),
    );
  }
}

Map<String, Object?> _jsonObject(Map<Object?, Object?> value) => {
  for (final MapEntry(:key, :value) in value.entries)
    key.toString(): _jsonValue(value),
};

Object? _jsonValue(Object? value) => switch (value) {
  final Map<Object?, Object?> map => _jsonObject(map),
  final List<Object?> list => [for (final item in list) _jsonValue(item)],
  _ => value,
};
