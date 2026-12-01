import 'dart:io';

import 'package:mibus_core/mibus_core.dart';

enum PositionOutcome {
  confirmed('true'),

  rejected('rejected'),

  notConfirmed('false');

  const PositionOutcome(this.csvValue);

  final String csvValue;
}

abstract interface class PositionLog {
  String? get location;

  void record(
    Position position, {
    DateTime? sentAt,
    required PositionOutcome outcome,
  });

  Future<void> flush();

  Future<void> close();
}

final class NullPositionLog implements PositionLog {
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

final class CsvPositionLog implements PositionLog {
  CsvPositionLog(this._sink, {this.location}) {
    _buffer.writeln(header);
  }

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

  static const String header = 'recordedAt,seq,lat,lng,accuracyM,sentAt,ack';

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

  final StringBuffer _buffer = StringBuffer();

  Future<void> _io = Future.value();
  bool _closed = false;

  @override
  final String? location;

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
