import 'package:flutter_riverpod/flutter_riverpod.dart';

final class StartTimings {
  const StartTimings({
    this.permissions,
    this.openShift,
    this.toEnRoute,
    this.serviceStart,
    this.firstStatus,
  });

  final Duration? permissions;

  final Duration? openShift;

  final Duration? toEnRoute;

  final Duration? serviceStart;

  final Duration? firstStatus;

  bool get waitingForService => toEnRoute != null && firstStatus == null;

  StartTimings copyWith({
    Duration? permissions,
    Duration? openShift,
    Duration? toEnRoute,
    Duration? serviceStart,
    Duration? firstStatus,
  }) => StartTimings(
    permissions: permissions ?? this.permissions,
    openShift: openShift ?? this.openShift,
    toEnRoute: toEnRoute ?? this.toEnRoute,
    serviceStart: serviceStart ?? this.serviceStart,
    firstStatus: firstStatus ?? this.firstStatus,
  );
}

final startTimingsProvider =
    NotifierProvider<StartTimingsController, StartTimings?>(
      StartTimingsController.new,
    );

final class StartTimingsController extends Notifier<StartTimings?> {
  StartTimings? _draft;

  @override
  StartTimings? build() => null;

  void begin() => _draft = const StartTimings();

  void permissions(Duration elapsed) =>
      _draft = _draft?.copyWith(permissions: elapsed);

  void openShift(Duration elapsed) =>
      _draft = _draft?.copyWith(openShift: elapsed);

  void reachedEnRoute(Duration elapsed) {
    final draft = _draft;
    _draft = null;
    if (draft == null) return;
    state = draft.copyWith(toEnRoute: elapsed);
  }

  void serviceStarted(Duration elapsed) {
    final current = state;
    if (current == null ||
        !current.waitingForService ||
        current.serviceStart != null) {
      return;
    }
    state = current.copyWith(serviceStart: elapsed);
  }

  void firstStatus(Duration elapsed) {
    final current = state;
    if (current == null || !current.waitingForService) return;
    state = current.copyWith(firstStatus: elapsed);
  }
}
