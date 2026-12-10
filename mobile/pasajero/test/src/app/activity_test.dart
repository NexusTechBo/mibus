import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';
import 'package:mibus_pasajero/src/app/activity.dart';

void main() {
  group('isVisibleLifecycleState', () {
    test('treats resumed, inactive and unknown as visible', () {
      for (final state in [
        null,
        AppLifecycleState.resumed,
        AppLifecycleState.inactive,
      ]) {
        expect(isVisibleLifecycleState(state), isTrue, reason: '$state');
      }
    });

    test('treats hidden, paused and detached as not visible', () {
      for (final state in [
        AppLifecycleState.hidden,
        AppLifecycleState.paused,
        AppLifecycleState.detached,
      ]) {
        expect(isVisibleLifecycleState(state), isFalse, reason: '$state');
      }
    });
  });
}
