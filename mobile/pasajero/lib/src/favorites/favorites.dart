import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:mibus_core/mibus_core.dart';

import '../location/geo.dart';
import '../storage/local_store.dart';

const String favoritesKey = 'favorites';

const String lastViewedLineKey = 'last-line';

const int savedPlaceDecimals = 5;

enum PlaceKind {
  home('home', 'Casa'),
  work('work', 'Trabajo');

  const PlaceKind(this.wireName, this.label);

  final String wireName;

  final String label;

  static PlaceKind? tryParse(Object? value) {
    for (final kind in values) {
      if (kind.wireName == value) return kind;
    }
    return null;
  }
}

Direction? tryParseDirection(Object? wireName) {
  for (final direction in Direction.values) {
    if (direction.wireName == wireName) return direction;
  }
  return null;
}

final class FavoriteLine {
  const FavoriteLine({
    required this.id,
    required this.code,
    required this.name,
    required this.color,
    this.direction,
  });

  final String id;

  final String code;

  final String name;

  final String color;

  final Direction? direction;

  Direction get openDirection => direction ?? Direction.outbound;

  Map<String, Object?> toJson() => {
    'id': id,
    'code': code,
    'name': name,
    'color': color,
    'direction': ?direction?.wireName,
  };

  static FavoriteLine? tryFromJson(Object? json) {
    if (json is! Map) return null;
    final id = json['id'];
    final code = json['code'];
    final name = json['name'];
    final color = json['color'];
    if (id is! String || code is! String || name is! String) return null;
    return FavoriteLine(
      id: id,
      code: code,
      name: name,
      color: color is String ? color : '',
      direction: tryParseDirection(json['direction']),
    );
  }

  @override
  bool operator ==(Object other) =>
      other is FavoriteLine &&
      other.id == id &&
      other.code == code &&
      other.name == name &&
      other.color == color &&
      other.direction == direction;

  @override
  int get hashCode => Object.hash(id, code, name, color, direction);
}

final class Favorites {
  const Favorites({this.lines = const [], this.places = const {}});

  static const Favorites empty = Favorites();

  final List<FavoriteLine> lines;

  final Map<PlaceKind, GeoPoint> places;

  bool isFavorite(String lineId) => lines.any((line) => line.id == lineId);

  GeoPoint? place(PlaceKind kind) => places[kind];

  Favorites withLines(List<FavoriteLine> next) =>
      Favorites(lines: List.unmodifiable(next), places: places);

  Favorites withPlaces(Map<PlaceKind, GeoPoint> next) =>
      Favorites(lines: lines, places: Map.unmodifiable(next));

  Map<String, Object?> toJson() => {
    'lines': [for (final line in lines) line.toJson()],
    'places': {
      for (final MapEntry(:key, :value) in places.entries)
        key.wireName: {'lat': value.lat, 'lng': value.lng},
    },
  };

  static Favorites fromJson(Object? json) {
    if (json is! Map) return empty;
    final rawLines = json['lines'];
    final rawPlaces = json['places'];
    final lines = <FavoriteLine>[
      if (rawLines is List)
        for (final item in rawLines) ?FavoriteLine.tryFromJson(item),
    ];
    final places = <PlaceKind, GeoPoint>{};
    if (rawPlaces is Map) {
      for (final MapEntry(:key, :value) in rawPlaces.entries) {
        final kind = PlaceKind.tryParse(key);
        if (kind == null || value is! Map) continue;
        final lat = value['lat'];
        final lng = value['lng'];
        if (lat is num && lng is num) {
          places[kind] = (lat: lat.toDouble(), lng: lng.toDouble());
        }
      }
    }
    return Favorites(
      lines: List.unmodifiable(lines),
      places: Map.unmodifiable(places),
    );
  }
}

final favoritesProvider = NotifierProvider<FavoritesController, Favorites>(
  FavoritesController.new,
);

final class FavoritesController extends Notifier<Favorites> {
  bool _changed = false;

  @override
  Favorites build() {
    unawaited(_load());
    return Favorites.empty;
  }

  Future<void> _load() async {
    Object? stored;
    try {
      stored = await ref.read(settingsStoreProvider).read(favoritesKey);
    } on Exception {
      stored = null;
    }
    if (!ref.mounted || _changed) return;
    state = Favorites.fromJson(stored);
  }

  void toggleLine(FavoriteLine line) {
    final current = state.lines;
    final next = state.isFavorite(line.id)
        ? [
            for (final item in current)
              if (item.id != line.id) item,
          ]
        : [...current, line];
    _save(state.withLines(next));
  }

  void refreshLine(FavoriteLine line) {
    final current = state.lines;
    final index = current.indexWhere((item) => item.id == line.id);
    if (index < 0 || current[index] == line) return;
    _save(state.withLines([...current]..[index] = line));
  }

  void setPlace(PlaceKind kind, GeoPoint point) => _save(
    state.withPlaces({
      ...state.places,
      kind: roundPoint(point, savedPlaceDecimals),
    }),
  );

  void clearPlace(PlaceKind kind) =>
      _save(state.withPlaces({...state.places}..remove(kind)));

  void _save(Favorites next) {
    _changed = true;
    state = next;
    unawaited(
      ref.read(settingsStoreProvider).write(favoritesKey, next.toJson()),
    );
  }
}

final lastViewedLineProvider =
    NotifierProvider<LastViewedLineController, String?>(
      LastViewedLineController.new,
    );

final class LastViewedLineController extends Notifier<String?> {
  bool _changed = false;

  @override
  String? build() {
    unawaited(_load());
    return null;
  }

  Future<void> _load() async {
    Object? stored;
    try {
      stored = await ref.read(settingsStoreProvider).read(lastViewedLineKey);
    } on Exception {
      stored = null;
    }
    if (!ref.mounted || _changed) return;
    if (stored is String && stored.isNotEmpty) state = stored;
  }

  void remember(String lineId) {
    if (state == lineId) return;
    _changed = true;
    state = lineId;
    unawaited(ref.read(settingsStoreProvider).write(lastViewedLineKey, lineId));
  }
}
