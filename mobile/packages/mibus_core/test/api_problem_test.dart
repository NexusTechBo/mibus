import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_core/mibus_core.dart';

DioException _dioError({
  required int status,
  Object? data,
  Map<String, List<String>> headers = const {},
}) {
  final options = RequestOptions(path: '/x');
  return DioException.badResponse(
    statusCode: status,
    requestOptions: options,
    response: Response<Object?>(
      requestOptions: options,
      statusCode: status,
      data: data,
      headers: Headers.fromMap(headers),
    ),
  );
}

void main() {
  group('ApiProblem.fromDioException', () {
    test('reads the standard fields and the bus-in-shift extensions', () {
      final problem = ApiProblem.fromDioException(
        _dioError(
          status: 409,
          data: {
            'type': 'bus-in-shift',
            'title': 'Bus en turno',
            'status': 409,
            'detail': 'El interno 27 está en turno.',
            'internalNumber': '27',
            'driverName': 'Roberto Choque',
          },
        ),
      );

      expect(problem.status, 409);
      expect(problem.type, 'bus-in-shift');
      expect(problem.hasType('bus-in-shift'), isTrue);
      expect(problem.title, 'Bus en turno');
      expect(problem.detail, 'El interno 27 está en turno.');
      expect(problem.stringExtension('internalNumber'), '27');
      expect(problem.stringExtension('driverName'), 'Roberto Choque');
      expect(problem.extensions.containsKey('type'), isFalse);
      expect(problem.isNetworkError, isFalse);
    });

    test('reads the tenants of tenant-selection-required', () {
      final problem = ApiProblem.fromDioException(
        _dioError(
          status: 409,
          data: {
            'type': 'tenant-selection-required',
            'tenants': [
              {'slug': 'central-a', 'name': 'Central A'},
              {'slug': 'central-b', 'name': 'Central B'},
              'basura',
            ],
          },
        ),
      );

      expect(problem.listExtension('tenants'), [
        {'slug': 'central-a', 'name': 'Central A'},
        {'slug': 'central-b', 'name': 'Central B'},
      ]);
      expect(problem.listExtension('missing'), isEmpty);
    });

    test('reads an integer extension such as shiftId-like counters', () {
      final problem = ApiProblem.fromDioException(
        _dioError(
          status: 409,
          data: {'type': 'line-has-active-shifts', 'activeShifts': 3.0},
        ),
      );

      expect(problem.intExtension('activeShifts'), 3);
      expect(problem.intExtension('type'), isNull);
    });

    test('parses Retry-After in seconds', () {
      final problem = ApiProblem.fromDioException(
        _dioError(
          status: 429,
          data: {'type': 'too-many-requests'},
          headers: {
            'retry-after': ['42'],
          },
        ),
      );

      expect(problem.retryAfter, const Duration(seconds: 42));
    });

    test('ignores an invalid Retry-After', () {
      final problem = ApiProblem.fromDioException(
        _dioError(
          status: 503,
          data: {'type': 'live-unavailable'},
          headers: {
            'retry-after': ['Wed, 21 Oct 2026 07:28:00 GMT'],
          },
        ),
      );

      expect(problem.retryAfter, isNull);
    });

    test('decodes a body that arrived as text', () {
      final problem = ApiProblem.fromDioException(
        _dioError(status: 401, data: '{"type":"invalid-credentials"}'),
      );

      expect(problem.type, 'invalid-credentials');
    });

    test('tolerates a body that is not ProblemDetails', () {
      final problem = ApiProblem.fromDioException(
        _dioError(status: 502, data: '<html>Bad gateway</html>'),
      );

      expect(problem.status, 502);
      expect(problem.type, isNull);
      expect(problem.extensions, isEmpty);
    });

    test('marks errors without a response as network errors', () {
      final problem = ApiProblem.fromDioException(
        DioException.connectionError(
          requestOptions: RequestOptions(path: '/x'),
          reason: 'sin red',
        ),
      );

      expect(problem.isNetworkError, isTrue);
      expect(problem.status, isNull);
      expect(problem.cause, isA<DioException>());
    });
  });
}
