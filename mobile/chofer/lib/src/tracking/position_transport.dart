import 'package:mibus_core/mibus_core.dart';

/// Sends batches of positions to the backend.
///
/// The proof of concept measures two implementations behind this
/// interface (HTTP and SignalR); the loser will be deleted.
abstract interface class PositionTransport {
  /// The name shown in the UI and the stats.
  String get name;

  /// Sends [batch] and returns the server's confirmation.
  ///
  /// Throws an [Exception] (usually a [TransportException]) on failure; the
  /// caller retries with backoff.
  Future<PositionBatchResult> send(PositionBatch batch);

  /// Abandons a send that is still in flight and leaves the transport ready
  /// for a fresh attempt.
  ///
  /// The sender, which owns the timeout, calls it after a send times out
  /// and before retrying, so a stuck connection is never reused.
  Future<void> reset();

  /// Releases the network resources.
  Future<void> close();
}

/// A failed send.
///
/// A [rejected] failure means the server refused the batch as invalid
/// (HTTP 400 or a validation error from the hub): resending it can never
/// work, so the batch is discarded instead of retried. Every other failure
/// (401, 5xx, timeouts, network) is retried with backoff.
final class TransportException implements Exception {
  /// Creates an exception with a short [message] for the UI.
  const TransportException(
    this.message, {
    this.statusCode,
    this.cause,
    this.rejected = false,
  });

  /// Whether the server rejected the batch as structurally invalid.
  final bool rejected;

  /// A short description in Spanish, shown as the last error.
  final String message;

  /// The HTTP status code, if the server answered.
  final int? statusCode;

  /// The underlying error, if any.
  final Object? cause;

  @override
  String toString() => message;
}
