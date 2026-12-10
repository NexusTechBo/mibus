import 'dart:convert';

import 'package:mibus_core/api.dart';

import '../auth/api_client.dart';
import '../storage/local_db.dart';

final class PendingOccupancy {
  const PendingOccupancy({
    required this.shiftId,
    required this.level,
    required this.at,
  });

  final String shiftId;

  final OccupancyLevel level;

  final DateTime at;
}

final class ShiftRepository {
  ShiftRepository({required this._client, required this._kv});

  static const String snapshotKey = 'activeShift';

  static const String pendingEndKey = 'pendingEnd';

  static const String pendingOccupancyKey = 'pendingOccupancy';

  static const int busPageSize = 30;

  final DriverShiftsClient _client;
  final KeyValueStore _kv;

  Future<DriverAssignmentResponse> assignment() =>
      guardApi(() => _client.getDriverAssignment());

  Future<PagedResultOfDriverBusOptionResponse> buses({
    String? query,
    int page = 1,
    int pageSize = busPageSize,
  }) => guardApi(
    () => _client.listDriverBuses(
      q: query == null || query.trim().isEmpty ? null : query.trim(),
      page: page,
      pageSize: pageSize,
    ),
  );

  Future<DriverShiftResponse> start({
    required String busId,
    required Direction direction,
    bool takeover = false,
  }) => guardApi(
    () => _client.startDriverShift(
      body: StartDriverShiftRequest(
        busId: busId,
        direction: direction,
        takeover: takeover,
      ),
    ),
  );

  Future<DriverShiftResponse> shift(String id) =>
      guardApi(() => _client.getDriverShift(id: id));

  Future<DriverShiftResponse> switchDirection(String id, Direction direction) =>
      guardApi(
        () => _client.switchDriverShiftDirection(
          id: id,
          body: SwitchDirectionRequest(direction: direction),
        ),
      );

  Future<DriverShiftResponse> end(String id) =>
      guardApi(() => _client.endDriverShift(id: id));

  Future<void> reportOccupancy(String id, OccupancyLevel level) => guardApi(
    () => _client.reportDriverShiftOccupancy(
      id: id,
      body: ReportOccupancyRequest(level: level),
    ),
  );

  Future<DriverShiftHistoryResponse> history(
    ShiftPeriod period, {
    int page = 1,
    int pageSize = 20,
  }) => guardApi(
    () => _client.listDriverShifts(
      period: period,
      page: page,
      pageSize: pageSize,
    ),
  );

  DriverShiftResponse? readSnapshot(String driverId) {
    final json = _readJson(snapshotKey);
    if (json == null || json['driverId'] != driverId) return null;
    final shift = json['shift'];
    if (shift is! Map<String, Object?>) return null;
    try {
      return DriverShiftResponse.fromJson(shift);
    } on Object {
      return null;
    }
  }

  void saveSnapshot(String driverId, DriverShiftResponse shift) =>
      _writeJson(snapshotKey, {'driverId': driverId, 'shift': shift.toJson()});

  void clearSnapshot() => _remove(snapshotKey);

  String? readPendingEnd(String driverId) {
    final json = _readJson(pendingEndKey);
    if (json == null || json['driverId'] != driverId) return null;
    final shiftId = json['shiftId'];
    return shiftId is String ? shiftId : null;
  }

  void savePendingEnd(String driverId, String shiftId) =>
      _writeJson(pendingEndKey, {'driverId': driverId, 'shiftId': shiftId});

  void clearPendingEnd(String shiftId) {
    if (_readJson(pendingEndKey)?['shiftId'] == shiftId) _remove(pendingEndKey);
  }

  PendingOccupancy? readPendingOccupancy() {
    final json = _readJson(pendingOccupancyKey);
    if (json == null) return null;
    final shiftId = json['shiftId'];
    final at = json['at'] is String
        ? DateTime.tryParse(json['at'] as String)
        : null;
    final level = OccupancyLevel.values
        .where((value) => value.value == json['level'])
        .firstOrNull;
    if (shiftId is! String || at == null || level == null) return null;
    return PendingOccupancy(shiftId: shiftId, level: level, at: at.toUtc());
  }

  void savePendingOccupancy(PendingOccupancy pending) =>
      _writeJson(pendingOccupancyKey, {
        'shiftId': pending.shiftId,
        'level': pending.level.value,
        'at': pending.at.toUtc().toIso8601String(),
      });

  void clearPendingOccupancy() => _remove(pendingOccupancyKey);

  Map<String, Object?>? _readJson(String key) {
    try {
      final raw = _kv.read(key);
      if (raw == null) return null;
      final decoded = jsonDecode(raw);
      return decoded is Map<String, Object?> ? decoded : null;
    } on Exception {
      return null;
    }
  }

  void _writeJson(String key, Map<String, Object?> value) {
    try {
      _kv.write(key, jsonEncode(value));
    } on Exception catch (_) {}
  }

  void _remove(String key) {
    try {
      _kv.remove(key);
    } on Exception catch (_) {}
  }
}
