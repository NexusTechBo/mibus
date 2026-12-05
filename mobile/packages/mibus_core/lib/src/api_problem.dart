import 'dart:convert';

import 'package:dio/dio.dart';

final class ApiProblem implements Exception {
  const ApiProblem({
    this.status,
    this.type,
    this.title,
    this.detail,
    this.retryAfter,
    this.extensions = const {},
    this.cause,
  });

  factory ApiProblem.fromDioException(DioException exception) {
    final response = exception.response;
    if (response == null) return ApiProblem(cause: exception);
    final body = _asMap(_decodeIfText(response.data));
    const standard = {'type', 'title', 'status', 'detail', 'instance'};
    return ApiProblem(
      status: response.statusCode,
      type: body['type'] is String ? body['type'] as String : null,
      title: body['title'] is String ? body['title'] as String : null,
      detail: body['detail'] is String ? body['detail'] as String : null,
      retryAfter: _parseRetryAfter(response.headers.value('retry-after')),
      extensions: {
        for (final MapEntry(:key, :value) in body.entries)
          if (!standard.contains(key)) key: value,
      },
      cause: exception,
    );
  }

  final int? status;

  final String? type;

  final String? title;

  final String? detail;

  final Duration? retryAfter;

  final Map<String, Object?> extensions;

  final Object? cause;

  bool get isNetworkError => status == null;

  bool hasType(String value) => type == value;

  String? stringExtension(String key) {
    final value = extensions[key];
    return value is String ? value : null;
  }

  int? intExtension(String key) {
    final value = extensions[key];
    if (value is int) return value;
    if (value is double && value == value.truncateToDouble()) {
      return value.toInt();
    }
    return null;
  }

  List<Map<String, Object?>> listExtension(String key) {
    final value = extensions[key];
    if (value is! List) return const [];
    return [
      for (final item in value)
        if (item is Map) _asMap(item),
    ];
  }

  @override
  String toString() =>
      'ApiProblem(status: $status, type: $type, title: $title, '
      'detail: $detail)';
}

Map<String, Object?> _asMap(Object? value) => value is Map
    ? {
        for (final MapEntry(:key, :value) in value.entries)
          key.toString(): value,
      }
    : const {};

Duration? _parseRetryAfter(String? value) {
  if (value == null) return null;
  final seconds = int.tryParse(value.trim());
  if (seconds == null || seconds < 0) return null;
  return Duration(seconds: seconds);
}

Object? _decodeIfText(Object? data) {
  if (data is! String || data.isEmpty) return data;
  try {
    return jsonDecode(data);
  } on FormatException {
    return null;
  }
}
