import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/token_refresher.dart';
import 'package:mibus_chofer/src/shift/assignment_provider.dart';
import 'package:mibus_core/mibus_core.dart';

void main() {
  group('retryUnlessSessionEnded', () {
    test('does not retry when the session ended', () {
      expect(
        retryUnlessSessionEnded(
          0,
          const SessionEndedException(SessionEndReason.signedOut),
        ),
        isNull,
      );
    });

    test('backs off other errors and gives up after 10 tries', () {
      const error = ApiProblem(status: 503);
      expect(
        retryUnlessSessionEnded(0, error),
        const Duration(milliseconds: 200),
      );
      expect(
        retryUnlessSessionEnded(3, error),
        const Duration(milliseconds: 1600),
      );
      expect(
        retryUnlessSessionEnded(9, error),
        const Duration(milliseconds: 6400),
      );
      expect(retryUnlessSessionEnded(10, error), isNull);
    });
  });
}
