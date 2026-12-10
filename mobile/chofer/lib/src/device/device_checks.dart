import 'dart:async';
import 'dart:io';

import 'package:battery_plus/battery_plus.dart';
import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../app/providers.dart';

final class ConnectionCheck {
  const ConnectionCheck({required this.reachable, this.clockSkew});

  static const Duration maxClockSkew = Duration(seconds: 60);

  final bool reachable;

  final Duration? clockSkew;

  bool get clockWrong {
    final skew = clockSkew;
    return skew != null && skew.abs() > maxClockSkew;
  }
}

abstract interface class HealthProbe {
  Future<ConnectionCheck> check();
}

final class DioHealthProbe implements HealthProbe {
  DioHealthProbe(
    this._dio, {
    this._now = DateTime.now,
    this.timeout = const Duration(seconds: 5),
  });

  final Dio _dio;
  final DateTime Function() _now;

  final Duration timeout;

  @override
  Future<ConnectionCheck> check() async {
    final sentAt = _now().toUtc();
    final Response<Object?> response;
    try {
      response = await _dio
          .get<Object?>(
            '/health',
            options: Options(
              responseType: ResponseType.plain,
              sendTimeout: timeout,
              receiveTimeout: timeout,
              validateStatus: (_) => true,
            ),
          )
          .timeout(timeout);
    } on DioException {
      return const ConnectionCheck(reachable: false);
    } on TimeoutException {
      return const ConnectionCheck(reachable: false);
    }
    final receivedAt = _now().toUtc();
    final serverDate = _parseDate(response.headers.value('date'));
    final midpoint = sentAt.add(receivedAt.difference(sentAt) ~/ 2);
    return ConnectionCheck(
      reachable: response.statusCode == 200,
      clockSkew: serverDate == null ? null : midpoint.difference(serverDate),
    );
  }

  static DateTime? _parseDate(String? value) {
    if (value == null) return null;
    try {
      return HttpDate.parse(value).toUtc();
    } on Exception {
      return null;
    }
  }
}

final class BatteryCheck {
  const BatteryCheck({required this.level, required this.charging});

  static const int lowLevel = 30;

  final int level;

  final bool charging;

  bool get low => level < lowLevel && !charging;
}

abstract interface class BatteryReader {
  Future<BatteryCheck?> read();
}

final class PluginBatteryReader implements BatteryReader {
  PluginBatteryReader([Battery? battery]) : _battery = battery ?? Battery();

  final Battery _battery;

  @override
  Future<BatteryCheck?> read() async {
    try {
      final level = await _battery.batteryLevel;
      if (level < 0 || level > 100) return null;
      final batteryState = await _battery.batteryState;
      return BatteryCheck(
        level: level,
        charging:
            batteryState == BatteryState.charging ||
            batteryState == BatteryState.full,
      );
    } on Exception {
      return null;
    }
  }
}

final healthProbeProvider = Provider<HealthProbe>(
  (ref) => DioHealthProbe(ref.watch(publicDioProvider)),
);

final batteryReaderProvider = Provider<BatteryReader>(
  (ref) => PluginBatteryReader(),
);

final connectionCheckProvider = FutureProvider.autoDispose<ConnectionCheck>(
  (ref) => ref.watch(healthProbeProvider).check(),
  retry: (_, _) => null,
);

final batteryCheckProvider = FutureProvider.autoDispose<BatteryCheck?>(
  (ref) => ref.watch(batteryReaderProvider).read(),
  retry: (_, _) => null,
);
