import 'dart:io';

import 'package:mibus_core/mibus_core.dart';

/// What happened to a position, written in the `ack` column of the CSV.
enum PositionOutcome {
  /// Confirmed by the server (`seq <= lastSeq`).
  confirmed('true'),

  /// Discarded because the server rejected its batch as invalid (HTTP 400
  /// or a hub validation error).
  rejected('rejected'),

  /// Never confirmed: dropped because the queue was full, or still pending
  /// when the session ended.
  notConfirmed('false');

  const PositionOutcome(this.csvValue);

  /// The value of the `ack` column.
  final String csvValue;
}

/// A local record of what happened to each position of a session.
abstract interface class PositionLog {
  /// Where the log is stored, or `null` if it is not a file.
  String? get location;

  /// Records the final state of [position].
  ///
  /// [sentAt] is when the send that settled it started (`null` if it was
  /// never settled by the server).
  void record(
    Position position, {
    DateTime? sentAt,
    required PositionOutcome outcome,
  });

  /// Writes buffered rows to storage.
  Future<void> flush();

  /// Flushes and closes the log.
  Future<void> close();
}

/// A [PositionLog] that discards everything.
final class NullPositionLog implements PositionLog {
  /// Creates the log.
  const NullPositionLog();

  @override
  String? get location => null;

  @override
  void record(
    Position position, {
    DateTime? sentAt,
    required PositionOutcome outcome,
  }) {}

  @override
  Future<void> flush() async {}

  @override
  Future<void> close() async {}
}

/// A [PositionLog] written as CSV, one file per session.
///
/// Columns: `recordedAt,seq,lat,lng,accuracyM,sentAt,ack`, with UTC
/// ISO-8601 timestamps; `ack` is `true`, `false` or `rejected` (see
/// [PositionOutcome]). Rows are written when a position leaves the queue,
/// so they are not in `seq` order; sort by `seq` to analyse.
///
/// Rows are kept in memory and reach the file on [flush] (the session
/// flushes on every tick, ~15 s) and on [close].
final class CsvPositionLog implements PositionLog {
  /// Creates a log that writes to [sink]; [location] is shown in the UI.
  CsvPositionLog(this._sink, {this.location}) {
    _buffer.writeln(header);
  }

  /// Creates the file `poc-<start>-<session>.csv` in [directory].
  static Future<CsvPositionLog> create({
    required Directory directory,
    required String sessionId,
    required DateTime startedAt,
  }) async {
    await directory.create(recursive: true);
    final file = File.fromUri(
      directory.uri.resolve(csvFileName(sessionId, startedAt)),
    );
    final sink = file.openWrite(mode: FileMode.writeOnlyAppend);
    return CsvPositionLog(sink, location: file.path);
  }

  /// The first line of the file.
  static const String header = 'recordedAt,seq,lat,lng,accuracyM,sentAt,ack';

  /// The file name for a session, e.g. `poc-20261203T140510Z-3f2b8c1e.csv`.
  static String csvFileName(String sessionId, DateTime startedAt) {
    final stamp = startedAt
        .toUtc()
        .toIso8601String()
        .replaceAll(RegExp(r'[-:]'), '')
        .replaceFirst(RegExp(r'\.\d+'), '');
    final shortId = sessionId.length > 8
        ? sessionId.substring(0, 8)
        : sessionId;
    return 'poc-$stamp-$shortId.csv';
  }

  /// Formats one row of the file.
  static String formatRow(
    Position position, {
    DateTime? sentAt,
    required PositionOutcome outcome,
  }) => [
    position.recordedAt.toUtc().toIso8601String(),
    position.seq,
    position.lat,
    position.lng,
    position.accuracyM,
    sentAt?.toUtc().toIso8601String() ?? '',
    outcome.csvValue,
  ].join(',');

  final IOSink _sink;

  /// Rows recorded but not yet handed to [_sink].
  final StringBuffer _buffer = StringBuffer();

  /// The tail of the chain that serializes every write, flush and close.
  ///
  /// `IOSink` throws a `StateError` if it is written while a flush or close
  /// is running, so [record] only touches [_buffer] and the sink is used
  /// from this chain alone, one operation at a time.
  Future<void> _io = Future.value();
  bool _closed = false;

  @override
  final String? location;

  /// Whether [close] was called; later rows are ignored.
  bool get isClosed => _closed;

  @override
  void record(
    Position position, {
    DateTime? sentAt,
    required PositionOutcome outcome,
  }) {
    if (_closed) return;
    _buffer.writeln(formatRow(position, sentAt: sentAt, outcome: outcome));
  }

  @override
  Future<void> flush() {
    if (_closed) return _io;
    return _enqueue(_writeBuffer);
  }

  @override
  Future<void> close() {
    if (_closed) return _io;
    _closed = true;
    return _enqueue(() async {
      await _writeBuffer();
      await _sink.close();
    });
  }

  Future<void> _enqueue(Future<void> Function() operation) {
    // A failed operation must not block the ones after it.
    final next = _io.then((_) => operation()).catchError((Object _) {});
    _io = next;
    return next;
  }

  Future<void> _writeBuffer() async {
    if (_buffer.isEmpty) return;
    final text = _buffer.toString();
    _buffer.clear();
    _sink.write(text);
    await _sink.flush();
  }
}
