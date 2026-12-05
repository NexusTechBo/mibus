import 'dart:async';

import 'package:flutter_foreground_task/flutter_foreground_task.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator/geolocator.dart';
import 'package:integration_test/integration_test.dart';

const _key = 'mibus.spike.d3';
const _storage = FlutterSecureStorage();

@pragma('vm:entry-point')
void spikeTaskCallback() {
  FlutterForegroundTask.setTaskHandler(_SpikeTaskHandler());
}

final class _SpikeTaskHandler extends TaskHandler {
  @override
  Future<void> onStart(DateTime timestamp, TaskStarter starter) async {
    final seen = await _storage.read(key: _key);
    final written = 'service-${DateTime.now().microsecondsSinceEpoch}';
    await _storage.write(key: _key, value: written);
    FlutterForegroundTask.sendDataToMain({'seen': seen, 'written': written});
  }

  @override
  void onReceiveData(Object data) {
    if (data != 'read') return;
    unawaited(() async {
      final seen = await _storage.read(key: _key);
      FlutterForegroundTask.sendDataToMain({'seenLater': seen});
    }());
  }

  @override
  void onRepeatEvent(DateTime timestamp) {}

  @override
  Future<void> onDestroy(DateTime timestamp, bool isTimeout) async {}
}

void main() {
  IntegrationTestWidgetsFlutterBinding.ensureInitialized();

  testWidgets('UI and service engines see each other secure storage writes', (
    tester,
  ) async {
    final permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied) {
      await Geolocator.requestPermission();
    }
    FlutterForegroundTask.initCommunicationPort();
    FlutterForegroundTask.init(
      androidNotificationOptions: AndroidNotificationOptions(
        channelId: 'mibus_spike',
        channelName: 'Spike',
      ),
      iosNotificationOptions: const IOSNotificationOptions(),
      foregroundTaskOptions: ForegroundTaskOptions(
        eventAction: ForegroundTaskEventAction.nothing(),
      ),
    );

    final messages = StreamController<Map<Object?, Object?>>.broadcast();
    void onData(Object data) {
      if (data is Map) messages.add(data);
    }

    FlutterForegroundTask.addTaskDataCallback(onData);
    addTearDown(() async {
      FlutterForegroundTask.removeTaskDataCallback(onData);
      await FlutterForegroundTask.stopService();
      await _storage.delete(key: _key);
      await messages.close();
    });

    final fromUi = 'ui-${DateTime.now().microsecondsSinceEpoch}';
    await _storage.write(key: _key, value: fromUi);

    final first = messages.stream.first.timeout(const Duration(seconds: 30));
    final result = await FlutterForegroundTask.startService(
      serviceId: 905,
      serviceTypes: const [ForegroundServiceTypes.location],
      notificationTitle: 'Spike D3',
      notificationText: 'secure storage',
      callback: spikeTaskCallback,
    );
    expect(result, isA<ServiceRequestSuccess>());

    final started = await first;
    expect(started['seen'], fromUi);
    expect(await _storage.read(key: _key), started['written']);

    final again = 'ui-again-${DateTime.now().microsecondsSinceEpoch}';
    await _storage.write(key: _key, value: again);
    final later = messages.stream.first.timeout(const Duration(seconds: 10));
    FlutterForegroundTask.sendDataToTask('read');
    expect((await later)['seenLater'], again);
  });
}
