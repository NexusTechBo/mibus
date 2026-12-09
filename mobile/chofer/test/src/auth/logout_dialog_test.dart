import 'package:flutter_test/flutter_test.dart';
import 'package:mibus_chofer/src/auth/logout_dialog.dart';

void main() {
  test('logoutWarning only mentions the queue when something is pending', () {
    expect(
      logoutWarning(0),
      'Para volver a entrar necesitarás tu CI y tu PIN.',
    );
    expect(
      logoutWarning(1),
      endsWith('Queda 1 posición sin enviar en este celular y se borrará.'),
    );
    expect(
      logoutWarning(240),
      endsWith(
        'Quedan 240 posiciones sin enviar en este celular y se borrarán.',
      ),
    );
  });
}
