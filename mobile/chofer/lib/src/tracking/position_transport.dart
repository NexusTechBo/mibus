import 'package:mibus_core/mibus_core.dart';

abstract interface class PositionTransport {
  String get name;

  Future<PositionBatchResult> send(PositionBatch batch);

  Future<void> reset();

  Future<void> close();
}

final class TransportException implements Exception {
  const TransportException(
    this.message, {
    this.statusCode,
    this.cause,
    this.rejected = false,
    this.noActiveShift = false,
  });

  final bool rejected;

  final bool noActiveShift;

  final String message;

  final int? statusCode;

  final Object? cause;

  @override
  String toString() => message;
}
